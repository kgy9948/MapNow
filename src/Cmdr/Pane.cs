// 한 쪽 창: 탭 줄 · 길 표시줄 · 목록 · 상태 줄
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    public sealed class FTab
    {
        // 따로 기억한 폴더에 들어가기 전의 모습 (나올 때 되돌림)
        internal bool Own, BDesc; internal GridView BView; internal string BSort = "name", BGroup = "";
        public string Loc = "pc:", SortBy = "name", Filter = "", Cursor; public bool Desc, Locked; public GridView View; public string Group = ""; public List<string> Hist = new List<string>(); public int Pos = -1;
        public object Save() => MiniJson.O("loc", Loc, "sort", SortBy, "desc", Desc, "lock", Locked, "view", View.ToString(), "group", Group);
        public static FTab Read(object o) { Enum.TryParse(MiniJson.Str(o, "view") ?? "", out GridView v); return new FTab { Loc = MiniJson.Str(o, "loc") ?? "pc:", SortBy = MiniJson.Str(o, "sort") ?? "name", Desc = MiniJson.Bool(o, false, "desc"), Locked = MiniJson.Bool(o, false, "lock"), View = v, Group = MiniJson.Str(o, "group") ?? "" }; }
        public FTab Clone() { var t = (FTab)MemberwiseClone(); t.Hist = new List<string>(Hist); t.Locked = false; return t; }
    }

    /// <summary>창이 다시 만들어져도(테마 · 다른 화면) 남는 상태 — fm.json 에 저장</summary>
    public static class FmState
    {
        public static readonly List<FTab>[] Tabs = { new List<FTab>(), new List<FTab>() }; public static readonly int[] Cur = { 0, 0 }; public static int Active; public static double Split = 0.5; public static bool Dual = true, Stacked, Places = true; /// <summary>한 창 + 폴더 나무 (탐색기처럼)</summary>
        public static bool One; public static int Dock; public static int DockH = 220;
        static bool _loaded; static string FilePath => Path.Combine(Kit.DataDir, "fm.json");
        public static bool Hold;
        public static void Load(string start = null)
        {
            if (!_loaded)
            {
                _loaded = true; try { if (File.Exists(FilePath)) Read(MiniJson.Parse(File.ReadAllText(FilePath))); } catch (Exception ex) { Kit.Log("fm.json 읽기 실패: " + ex.Message); }
                if (Tabs[0].Count == 0) Tabs[0].Add(new FTab { Loc = "pc:" }); if (Tabs[1].Count == 0) Tabs[1].Add(new FTab { Loc = Vfs.KnownFolders().Select(x => x.Item2).FirstOrDefault() ?? "pc:" });
            }
        }
        static void Read(object j)
        {
            for (int i = 0; i < 2; i++) { var l = MiniJson.Arr(MiniJson.Get(j, i == 0 ? "a" : "b")); if (l == null || l.Count == 0) continue; Tabs[i].Clear(); Tabs[i].AddRange(l.Select(FTab.Read)); Cur[i] = Math.Max(0, Math.Min(Tabs[i].Count - 1, (int)MiniJson.Num(j, 0, i == 0 ? "ca" : "cb"))); }
            Active = (int)MiniJson.Num(j, 0, "active") == 1 ? 1 : 0; Split = Math.Max(0.1, Math.Min(0.9, MiniJson.Num(j, 0.5, "split"))); Dual = MiniJson.Bool(j, true, "dual"); Stacked = MiniJson.Bool(j, false, "stacked"); Places = MiniJson.Bool(j, true, "places"); One = MiniJson.Bool(j, false, "one"); Dock = (int)MiniJson.Num(j, 0, "dock"); DockH = Math.Max(100, (int)MiniJson.Num(j, 220, "dockh"));
        }
        public static object Snapshot() => MiniJson.O("a", Tabs[0].Select(t => t.Save()).ToList(), "b", Tabs[1].Select(t => t.Save()).ToList(), "ca", (double)Cur[0], "cb", (double)Cur[1], "active", (double)Active, "split", Split, "dual", Dual, "stacked", Stacked, "places", Places, "one", One, "dock", (double)Dock, "dockh", (double)DockH);
        public static void Restore(object j) => Read(j);
        public static void Save() { if (Hold || DevShot.On) return; try { File.WriteAllText(FilePath, MiniJson.Write(Snapshot()), new System.Text.UTF8Encoding(false)); } catch { } }
    }

    /// <summary>폴더마다 보기 · 정렬 · 묶기를 기억 (바꾼 폴더만, 가장 최근 500곳)</summary>
    static class FolderViews
    {
        static List<string[]> _l; static string F => Path.Combine(Kit.DataDir, "folder-views.txt"); public static bool On { get => Kit.GetBool("fm.perfolder", true); set => Kit.Set("fm.perfolder", value); }
        static List<string[]> L { get { if (_l == null) { _l = new List<string[]>(); try { if (File.Exists(F)) _l = File.ReadAllLines(F).Select(x => x.Split('\t')).Where(x => x.Length == 5).ToList(); } catch { } } return _l; } }
        public static void Keep(FTab t) { if (!On || Vfs.KindOf(t.Loc) != Place.Local) return; L.RemoveAll(x => string.Equals(x[0], t.Loc, StringComparison.OrdinalIgnoreCase)); L.Add(new[] { t.Loc, t.View.ToString(), t.SortBy, t.Desc ? "1" : "0", t.Group }); if (L.Count > 500) L.RemoveAt(0); if (!DevShot.On) try { File.WriteAllLines(F, L.Select(x => string.Join("\t", x))); } catch { } }
        public static void Apply(FTab t) { if (!On || Vfs.KindOf(t.Loc) != Place.Local) return; var x = L.FirstOrDefault(y => string.Equals(y[0], t.Loc, StringComparison.OrdinalIgnoreCase)); if (x == null) { if (t.Own) { t.View = t.BView; t.SortBy = t.BSort; t.Desc = t.BDesc; t.Group = t.BGroup; t.Own = false; } return; } if (!t.Own) { t.BView = t.View; t.BSort = t.SortBy; t.BDesc = t.Desc; t.BGroup = t.Group; t.Own = true; } Enum.TryParse(x[1], out t.View); t.SortBy = x[2]; t.Desc = x[3] == "1"; t.Group = x[4]; }
    }

    /// <summary>탭 줄 (직접 그림)</summary>
    sealed class TabStrip : Control
    {
        readonly Pane _p; readonly List<Rectangle> _r = new List<Rectangle>(); Rectangle _plus; int _hot = -1;
        public TabStrip(Pane p) { _p = p; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); Height = T.Fh(28); Dock = DockStyle.Top; AllowDrop = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(t.Window); Theme.HQ(g); _r.Clear(); int x = T.Dpi(2), n = _p.Tabs.Count, max = Math.Max(T.Dpi(46), Math.Min(T.Dpi(190), (Width - T.Dpi(36)) / Math.Max(1, n)));
            for (int i = 0; i < n; i++)
            {
                var tb = _p.Tabs[i]; string s = (tb.Locked ? "🔒 " : "") + Vfs.Title(tb.Loc); int w = Math.Min(max, TextRenderer.MeasureText(s, t.Font).Width + T.Dpi(34)); var r = new Rectangle(x, T.Dpi(2), w - T.Dpi(2), Height - T.Dpi(2)); _r.Add(r); x += w; bool sel = i == _p.TabIndex_;
                if (sel || i == _hot) using (var gp = Theme.RoundRect(new RectangleF(r.X, r.Y, r.Width, r.Height + T.Dpi(8)), T.Dpi(6))) using (var b = new SolidBrush(sel ? t.Surface : Kit.Mix(t.Window, t.Text, 0.05))) g.FillPath(b, gp);
                if (sel) using (var b = new SolidBrush(_p.IsActive ? t.Accent : t.InputBorder)) g.FillRectangle(b, r.X + T.Dpi(8), r.Y, r.Width - T.Dpi(16), T.Dpi(2));
                TextRenderer.DrawText(g, s, t.Font, new Rectangle(r.X + T.Dpi(8), r.Y, r.Width - T.Dpi(26), r.Height), sel ? t.Text : t.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                if ((sel || i == _hot) && n > 1) TextRenderer.DrawText(g, "×", t.Font, new Rectangle(r.Right - T.Dpi(20), r.Y, T.Dpi(18), r.Height), t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            _plus = new Rectangle(x, 0, T.Dpi(28), Height); TextRenderer.DrawText(g, "+", t.Bold, _plus, t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        int Hit(Point p) => _r.FindIndex(r => r.Contains(p));
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != _hot) { _hot = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { _hot = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i = Hit(e.Location); _p.Take();
            if (i < 0) { if (_plus.Contains(e.Location) && e.Button == MouseButtons.Left) _p.NewTab(_p.Loc); return; }
            if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && e.X > _r[i].Right - T.Dpi(20) && _p.Tabs.Count > 1)) { _p.CloseTab(i); return; }
            _p.SelectTab(i); if (e.Button == MouseButtons.Right) _p.Fm.ShowMenu(this, e.Location, "tab.new", "tab.dup", "tab.lock", "tab.other", "-", "tab.close", "tab.closeothers", "-", "tab.save", "tab.load");
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { if (Hit(e.Location) < 0 && !_plus.Contains(e.Location)) _p.NewTab(_p.Loc); }
        protected override void OnMouseWheel(MouseEventArgs e) { _p.SelectTab(Math.Max(0, Math.Min(_p.Tabs.Count - 1, _p.TabIndex_ - Math.Sign(e.Delta)))); }
        protected override void OnDragOver(DragEventArgs e) { int i = Hit(PointToClient(new Point(e.X, e.Y))); if (i >= 0 && i != _p.TabIndex_) _p.SelectTab(i, false); }
    }

    /// <summary>길 표시줄: 조각을 눌러 이동, 빈 곳을 누르면 직접 입력 (자동 완성)</summary>
    sealed class CrumbBar : Control
    {
        readonly Pane _p; readonly List<(Rectangle r, string loc)> _r = new List<(Rectangle, string)>(); int _hot = -1; TextBox _ed;
        public CrumbBar(Pane p) { _p = p; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); Height = T.Fh(30); Dock = DockStyle.Top; Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(t.Surface); _r.Clear(); var c = Vfs.Crumbs(_p.Loc); var w = c.Select(x => TextRenderer.MeasureText(g, x.text, t.Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width + T.Dpi(12)).ToList(); int sep = T.Dpi(10), avail = Width - T.Dpi(40), skip = 0; while (skip < c.Count - 1 && w.Skip(skip).Sum() + (c.Count - skip) * sep > avail) skip++;
            int x0 = T.Dpi(6); if (skip > 0) { TextRenderer.DrawText(g, "…", t.Font, new Rectangle(x0, 0, T.Dpi(18), Height), t.SubText, TextFormatFlags.VerticalCenter); _r.Add((new Rectangle(x0, 0, T.Dpi(18), Height), c[skip - 1].loc)); x0 += T.Dpi(18); }
            for (int i = skip; i < c.Count; i++)
            {
                var r = new Rectangle(x0, T.Dpi(4), Math.Min(w[i], Math.Max(T.Dpi(30), avail)), Height - T.Dpi(8)); _r.Add((r, c[i].loc)); bool hot = _r.Count - 1 == _hot;
                if (hot) using (var b = new SolidBrush(Kit.Mix(t.Surface, t.Accent, 0.14))) g.FillRectangle(b, r);
                TextRenderer.DrawText(g, c[i].text, i == c.Count - 1 ? t.Bold : t.Font, r, i == c.Count - 1 ? t.Text : t.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine); x0 += r.Width;
                if (i < c.Count - 1) { TextRenderer.DrawText(g, "›", t.Font, new Rectangle(x0, 0, sep, Height), t.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter); x0 += sep; }
            }
            TextRenderer.DrawText(g, "★", t.Font, new Rectangle(Width - T.Dpi(28), 0, T.Dpi(26), Height), Favs.Has(_p.Loc) ? t.Warn : Kit.Mix(t.Surface, t.SubText, 0.5), TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            using (var pen = new Pen(t.Border)) g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }
        protected override void OnMouseMove(MouseEventArgs e) { int h = _r.FindIndex(x => x.r.Contains(e.Location)); if (h != _hot) { _hot = h; Invalidate(); } Cursor = h >= 0 || e.X > Width - T.Dpi(28) ? Cursors.Hand : Cursors.IBeam; }
        protected override void OnMouseLeave(EventArgs e) { _hot = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            _p.Take(); if (e.X > Width - T.Dpi(28)) { Favs.Toggle(_p.Loc); Invalidate(); _p.Fm.Rail.Reload(); return; }
            int h = _r.FindIndex(x => x.r.Contains(e.Location)); if (e.Button == MouseButtons.Middle && h >= 0) { _p.NewTab(_r[h].loc); return; }
            if (e.Button == MouseButtons.Right) { _p.Fm.ShowMenu(this, e.Location, "clip.path", "nav.goto", "-", "nav.fav", "nav.term"); return; }
            if (h >= 0 && h < _r.Count - 1) _p.Go(_r[h].loc, Vfs.Title(_p.Loc)); else Edit();
        }
        public void Edit()
        {
            if (_ed != null) return; var t = T.Cur; _ed = new TextBox { Text = _p.Loc == "pc:" ? "" : _p.Loc, BorderStyle = BorderStyle.None, BackColor = t.Input, ForeColor = t.InputText, Font = t.Font, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.FileSystemDirectories };
            _ed.SetBounds(T.Dpi(10), (Height - _ed.PreferredHeight) / 2, Width - T.Dpi(44), _ed.PreferredHeight); Controls.Add(_ed); _ed.Focus(); _ed.SelectAll();
            _ed.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; End(); _p.Grid.Focus(); } else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; var x = _ed.Text; End(); _p.Grid.Focus(); _p.GoText(x); } }; _ed.LostFocus += (s, e) => End();
        }
        void End() { if (_ed == null) return; var e = _ed; _ed = null; Controls.Remove(e); e.Dispose(); Invalidate(); }
    }

    public static class Favs
    {
        public static List<string> All { get => (Kit.Get("fm.favs", "") ?? "").Split('\n').Where(x => x.Length > 0).ToList(); set => Kit.Set("fm.favs", string.Join("\n", value)); }
        /// <summary>"위치" 또는 "이름\t위치"</summary>
        public static (string name, string loc) Parse(string s) { int i = s.IndexOf('\t'); return i < 0 ? (Vfs.Title(s), s) : (s.Substring(0, i), s.Substring(i + 1)); }
        public static bool Has(string loc) => All.Any(x => string.Equals(Parse(x).loc, loc, StringComparison.OrdinalIgnoreCase));
        public static void Toggle(string loc) { var l = All; if (l.RemoveAll(x => string.Equals(Parse(x).loc, loc, StringComparison.OrdinalIgnoreCase)) == 0) l.Add(loc); All = l; }
    }

    public sealed class Pane : Panel
    {
        public readonly Fm Fm; public readonly int Side; public readonly FileGrid Grid; readonly TabStrip _tabs; readonly CrumbBar _crumb; readonly Label _stat; readonly TInput _filter; readonly Panel _frow;
        CancellationTokenSource _cts; int _gen; FileSystemWatcher _w; readonly System.Windows.Forms.Timer _wt = new System.Windows.Forms.Timer { Interval = 450 }; string _shown;
        public List<FTab> Tabs => FmState.Tabs[Side]; public int TabIndex_ => FmState.Cur[Side]; public FTab Tab => Tabs[Math.Min(TabIndex_, Tabs.Count - 1)]; public string Loc => Tab.Loc; public bool IsActive => FmState.Active == Side; public Pane Other => Fm.Panes[1 - Side];

        public Pane(Fm fm, int side)
        {
            Fm = fm; Side = side; var t = T.Cur; BackColor = t.Surface; Grid = new FileGrid { Dock = DockStyle.Fill }; _tabs = new TabStrip(this); _crumb = new CrumbBar(this);
            _stat = new Label { Dock = DockStyle.Bottom, Height = T.Fh(24), ForeColor = t.SubText, BackColor = t.Surface2, Font = t.Small, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(T.Dpi(8), 0, T.Dpi(8), 0), AutoEllipsis = true, UseMnemonic = false };
            _frow = new Panel { Dock = DockStyle.Bottom, Height = T.Fh(38), BackColor = t.Surface2, Visible = false, Padding = new Padding(T.Dpi(6), T.Dpi(3), T.Dpi(6), T.Dpi(3)) }; _filter = new TInput(200) { Dock = DockStyle.Fill }; _frow.Controls.Add(_filter);
            var ft = new System.Windows.Forms.Timer { Interval = 180 }; ft.Tick += (s, e) => { ft.Stop(); Tab.Filter = _filter.Text; Grid.Filter = _filter.Text; Stat(); }; _filter.Box.TextChanged += (s, e) => { ft.Stop(); ft.Start(); };
            _filter.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; ft.Stop(); FilterOff(); } else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; Grid.Focus(); } }; Disposed += (s, e) => { ft.Dispose(); _wt.Dispose(); _w?.Dispose(); _cts?.Cancel(); };
            Controls.Add(Grid); Controls.Add(_frow); Controls.Add(_stat); Controls.Add(_crumb); Controls.Add(_tabs);
            Grid.Took += () => Take(); Grid.Open += v => Fm.OpenItem(this, v); Grid.CursorMoved += () => { Tab.Cursor = Grid.Current?.Name; Stat(); if (IsActive) Fm.CursorChanged(); }; Grid.MarksChanged += () => { Stat(); if (IsActive) Fm.CursorChanged(); };
            Grid.Menu += p => Fm.ItemMenu(this, p); Grid.HeadMenu += p => Fm.ColumnMenu(this, p); Grid.LayoutChanged += SaveCols; Grid.NeedSize += v => Measure(new[] { v }); Grid.Renamed += (v, n) => Fm.Safe(() => Ops.Rename(v, n), () => Tab.Cursor = n);
            Grid.DragData = v => ClipX.Data(v, false); Grid.Dropped += (p, v, ef) => Fm.Drop(this, p, v?.Path ?? Loc, ef); Grid.DropEffect = (p, into) => p.Length > 0 && Vfs.KindOf(p[0]) == Place.Local && Vfs.KindOf(into ?? Loc) == Place.Local && Native.SameVolume(p[0], into ?? Loc) ? DragDropEffects.Move : DragDropEffects.Copy;
            Grid.MouseUp += (s, e) => { if (e.Button == MouseButtons.XButton1) Back(); else if (e.Button == MouseButtons.XButton2) Forward(); }; Grid.MouseDown += (s, e) => { if (e.Button == MouseButtons.Middle) BeginInvoke(new Action(() => { if (Grid.Current?.Dir == true && !Grid.Current.Up) NewTab(Grid.Current.Path, false); })); };
            _wt.Tick += (s, e) => { _wt.Stop(); Reload(); };
        }
        public void Take() { if (FmState.Active == Side) { Grid.Active = true; return; } FmState.Active = Side; Fm.ActiveChanged(); }
        public void Paint_() { Grid.Active = IsActive; _tabs.Invalidate(); _crumb.Invalidate(); Grid.Invalidate(); }

        // ── 열 (보기 방식이 아니라 곳의 종류마다 기억) ──
        string ColKey => "fm.cols." + Vfs.KindOf(Loc).ToString().ToLowerInvariant();
        static string DefCols(Place k) => k == Place.Home ? "name:200,size:110,extra:240" : k == Place.Registry ? "name:220,size:56,extra:190" : k == Place.Bin ? "name:200,extra:220,size:84,time:124" : k == Place.Recent ? "name:240,extra:260,accessed:130,size:76" : k == Place.Lib ? "name:220,extra:220,size:76,time:120" : k == Place.Set ? "name:200,size:76,time:120,extra:150" : k == Place.Archive ? "name:220,size:84,extra:60,time:124" : "name:210,ext:60,size:84,time:124,attr:64";
        void LoadCols() { Grid.Cols = Kit.Get(ColKey, DefCols(Vfs.KindOf(Loc))).Split(',').Select(x => x.Split(':')).Select(x => (GCol.Every.FirstOrDefault(c => c.Id == x[0]), int.TryParse(x.ElementAtOrDefault(1), out var w) ? w : 100)).Where(x => x.Item1 != null).ToList(); if (Grid.Cols.Count == 0 || Grid.Cols[0].col.Id != "name") Grid.Cols.Insert(0, (GCol.All[0], 200)); }
        void SaveCols() { Tab.SortBy = Grid.SortBy; Tab.Desc = Grid.Desc; FolderViews.Keep(Tab); var s = string.Join(",", Grid.Cols.Select(c => c.col.Id + ":" + c.w)); if (s != Kit.Get(ColKey, DefCols(Vfs.KindOf(Loc)))) Kit.Set(ColKey, s); FmState.Save(); }
        public void ToggleCol(string id) { int i = Grid.Cols.FindIndex(c => c.col.Id == id); if (i >= 0) Grid.Cols.RemoveAt(i); else { var c = GCol.Every.First(x => x.Id == id); Grid.Cols.Add((c, c.Width)); } SaveCols(); Grid.Invalidate(); if (!IsDisposed) Other.ReCols(); }
        public void ReCols() { LoadCols(); Grid.Invalidate(); }
        public void ResetCols() { Kit.Set(ColKey, null); LoadCols(); Grid.Invalidate(); Other.ReCols(); }

        // ── 이동 ──
        public void GoText(string text) { var x = Vfs.Normalize(text, Loc); if (Vfs.KindOf(x) == Place.Local && File.Exists(x)) { Go(Path.GetDirectoryName(x), Path.GetFileName(x)); return; } Go(x); }
        public void Go(string loc, string cursor = null, bool hist = true)
        {
            if (Tab.Locked && !string.Equals(loc, Tab.Loc, StringComparison.OrdinalIgnoreCase)) { NewTab(loc); return; }
            if (hist && (Tab.Pos < 0 || Tab.Hist[Tab.Pos] != loc)) { if (Tab.Hist.Count == 0) { Tab.Hist.Add(Tab.Loc); Tab.Pos = 0; } if (Tab.Hist[Tab.Pos] != loc) { Tab.Hist.RemoveRange(Tab.Pos + 1, Tab.Hist.Count - Tab.Pos - 1); Tab.Hist.Add(loc); if (Tab.Hist.Count > 60) Tab.Hist.RemoveAt(0); Tab.Pos = Tab.Hist.Count - 1; } }
            if (Tab.Loc != loc) { Tab.Loc = loc; if (Tab.Filter.Length > 0) Tab.Filter = ""; } Tab.Cursor = cursor; FolderViews.Apply(Tab); Show_(false); Recent(loc); FmState.Save();
        }
        static void Recent(string loc) { if (loc == "pc:" || loc.StartsWith("set:") || FmState.Hold) return; var l = (Kit.Get("fm.recent", "") ?? "").Split('\n').Where(x => x.Length > 0 && x != loc).Take(29).ToList(); l.Insert(0, loc); Kit.Set("fm.recent", string.Join("\n", l)); }
        public void Up() { var p = Vfs.Parent(Loc); if (p != null) Go(p, Vfs.Title(Loc)); }
        public void Back() { if (Tab.Pos > 0) { Tab.Pos--; Jump(); } } public void Forward() { if (Tab.Pos < Tab.Hist.Count - 1) { Tab.Pos++; Jump(); } }
        void Jump() { string from = Vfs.Title(Tab.Loc); Tab.Loc = Tab.Hist[Tab.Pos]; Tab.Cursor = from; FolderViews.Apply(Tab); Show_(false); FmState.Save(); }
        public void Reload() { if (!IsDisposed) Show_(true); }

        public void Show_(bool keep)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource(); var ct = _cts.Token; int gen = ++_gen; string loc = Loc; var tab = Tab; keep = keep && _shown == loc; Grid.View = tab.View; Grid.SortBy = tab.SortBy; Grid.Desc = tab.Desc; Grid.GroupId = tab.Group;
            if (!keep) { LoadCols(); if (_filter.Text != tab.Filter) _filter.Text = tab.Filter; _frow.Visible = tab.Filter.Length > 0; } _tabs.Invalidate(); _crumb.Invalidate(); if (IsActive) Fm.LocChanged();
            var slow = new System.Windows.Forms.Timer { Interval = 220 }; slow.Tick += (s, e) => { slow.Dispose(); if (gen == _gen && !IsDisposed) _stat.Text = "⏳ " + I18n.T("읽는 중…"); }; slow.Start();
            Task.Run(() =>
            {
                List<VItem> l = null; Exception err = null; try { l = Vfs.List(loc, ct); } catch (Exception ex) { err = ex is AggregateException a ? a.GetBaseException() : ex; }
                if (ct.IsCancellationRequested || IsDisposed) return;
                try { BeginInvoke(new Action(() => { slow.Dispose(); if (gen == _gen && !IsDisposed) Loaded(loc, l, err, keep); })); } catch { }
            });
        }
        void Loaded(string loc, List<VItem> l, Exception err, bool keep)
        {
            if (err != null)
            {
                if (err is OperationCanceledException) err = new IOException(I18n.T("취소했습니다"));
                if (Vfs.KindOf(loc) == Place.Local && _shown != null && !Native.Exists(loc)) { var p = loc; while (p != null && Vfs.KindOf(p) == Place.Local && !Native.Exists(p)) p = Vfs.Parent(p); if (p != null && p != loc) { Tab.Loc = p; Show_(false); return; } }
                Grid.Empty = err is UnauthorizedAccessException || Native.Code(err) == 5 ? I18n.T("열 수 있는 권한이 없습니다. (관리자로 다시 열기: 명령 '관리자로 다시 켜기')") : err.Message; l = new List<VItem>(); OpLog.Add(loc + " — " + err.Message, true);
            }
            else Grid.Empty = "비어 있습니다";
            bool hid = Fm.ShowHidden, sys = Fm.ShowSystem; Grid.Extra = v => (hid || !v.Hidden) && (sys || (v.Attr & Native.A_SYSTEM) == 0 || !v.Hidden); Grid.DirsFirst = Kit.GetBool("fm.dirsfirst", true);
            var up = Vfs.Parent(loc); if (up != null) l.Insert(0, new VItem { Name = "..", Path = up, Dir = true, Up = true }); _shown = loc; Grid.Tint = Fm.TintFor(this); { var pk = Vfs.KindOf(loc); Grid.HeadText = pk == Place.Bin ? c => c.Id == "extra" ? "원래 있던 곳" : c.Id == "time" ? "지운 날짜" : c.Title : pk == Place.Set || pk == Place.Lib ? c => c.Id == "extra" ? "폴더" : c.Title : pk == Place.Recent ? c => c.Id == "extra" ? "폴더" : c.Id == "accessed" ? "연 때" : c.Title : (Func<GCol, string>)null; } Grid.Active = IsActive;
            Grid.Extra = Grid.Extra; if (Grid.Filter != Tab.Filter) Grid.Filter = Tab.Filter; Grid.SetItems(l, keep ? null : Tab.Cursor, keep); Tab.Cursor = Grid.Current?.Name; Watch(loc); Stat(); if (IsActive) Fm.CursorChanged();
            if (Kit.GetBool("fm.autosize", false) && Vfs.KindOf(loc) == Place.Local) Measure(l.Where(v => v.Dir && !v.Up && !v.Link && v.Size < 0));
        }
        void Watch(string loc)
        {
            if (_w != null && _w.Path == loc) return; _w?.Dispose(); _w = null; if (Vfs.KindOf(loc) != Place.Local || !Directory.Exists(loc)) return;
            try { _w = new FileSystemWatcher(loc) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite, SynchronizingObject = this }; FileSystemEventHandler h = (s, e) => { if (!e.Name.EndsWith(".mapnow~") && !_wt.Enabled) _wt.Start(); }; _w.Created += h; _w.Deleted += h; _w.Changed += h; _w.Renamed += (s, e) => { if (!_wt.Enabled) _wt.Start(); }; _w.EnableRaisingEvents = true; } catch { _w = null; }
        }
        /// <summary>폴더 크기를 뒤에서 재서 채움</summary>
        public void Measure(IEnumerable<VItem> dirs)
        {
            var l = dirs.Where(d => d.Dir && !d.Up && Vfs.KindOf(d.Path) == Place.Local).ToList(); if (l.Count == 0) return; var ct = _cts.Token;
            Task.Run(() => { try { Parallel.ForEach(l, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, d => { var m = Ops.Measure(d.Path, ct); d.Size = m.size; d.Extra = I18n.F("파일 {0} · 폴더 {1}", m.files.ToString("N0"), m.dirs.ToString("N0")); try { BeginInvoke(new Action(() => { Grid.Invalidate(); Stat(); })); } catch { } }); try { BeginInvoke(new Action(() => { if (Grid.SortBy == "size") Grid.Apply(true); })); } catch { } } catch (OperationCanceledException) { } });
        }

        void Stat()
        {
            var m = Grid.Marked; string s;
            if (m.Count > 0) { long n = m.Where(v => v.Size > 0).Sum(v => v.Size); s = "✔ " + I18n.F("{0}개 표시 · {1}", m.Count.ToString("N0"), Kit.Size(n)) + (m.Any(v => v.Dir && v.Size < 0) ? " +" : ""); }
            else { int f = 0, d = 0; long n = 0; foreach (var v in Grid.Items) { if (v.Up) continue; if (v.Dir) d++; else { f++; if (v.Size > 0) n += v.Size; } } s = I18n.F("폴더 {0} · 파일 {1} · {2}", d.ToString("N0"), f.ToString("N0"), Kit.Size(n)); int hidn = Grid.AllItems.Count - Grid.Items.Count; if (hidn > 0) s += " · " + I18n.F("숨은 것 {0}", hidn); }
            if (Vfs.KindOf(Loc) == Place.Local) { long fr = Native.FreeSpace(Loc); if (fr >= 0) s += "      " + I18n.F("{0} 남음", Kit.Size(fr)); } _stat.Text = s;
        }

        // ── 탭 ──
        public void NewTab(string loc, bool go = true) { var t = Tab.Clone(); t.Loc = loc; t.Hist.Clear(); t.Pos = -1; t.Filter = ""; t.Cursor = null; Tabs.Insert(TabIndex_ + 1, t); if (go) { FmState.Cur[Side]++; Show_(false); } else _tabs.Invalidate(); FmState.Save(); }
        public void CloseTab(int i) { if (Tabs.Count <= 1 || Tabs[i].Locked) return; Fm.Closed.Push((Side, Tabs[i])); Tabs.RemoveAt(i); if (FmState.Cur[Side] > i || FmState.Cur[Side] >= Tabs.Count) FmState.Cur[Side]--; Show_(false); FmState.Save(); }
        public void SelectTab(int i, bool focus = true) { if (i < 0 || i >= Tabs.Count) return; bool ch = i != TabIndex_; FmState.Cur[Side] = i; if (ch) { Show_(false); FmState.Save(); } if (focus) Grid.Focus(); }
        public void EditPath() => _crumb.Edit(); public void FilterOn() { _frow.Visible = true; _filter.Box.Focus(); _filter.Box.SelectAll(); } public void FilterOff() { _filter.Text = ""; Tab.Filter = ""; Grid.Filter = ""; _frow.Visible = false; Grid.Focus(); Stat(); }
        public void SetView(GridView v) { Tab.View = v; Grid.View = v; Grid.Apply(true); FolderViews.Keep(Tab); FmState.Save(); }
        public void SetGroup(string id) { Tab.Group = id; Grid.GroupId = id; Grid.Apply(true); FolderViews.Keep(Tab); FmState.Save(); }
    }

    /// <summary>클립보드 · 끌기 자료 (탐색기와 주고받음, 압축 파일 · 서버 안 항목은 MapNow 끼리)</summary>
    static class ClipX
    {
        public static DataObject Data(IEnumerable<VItem> items, bool cut)
        {
            var l = items.ToList(); var d = new DataObject(); var loc = l.Where(i => Vfs.KindOf(i.Path) == Place.Local).Select(i => i.Path).ToArray(); if (loc.Length > 0) { var sc = new System.Collections.Specialized.StringCollection(); sc.AddRange(loc); d.SetFileDropList(sc); }
            if (loc.Length != l.Count) d.SetData("SwiftHaul.items", string.Join("\n", l.Select(i => i.Path))); d.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5))); return d;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber(); static HashSet<string> _cut = new HashSet<string>(StringComparer.OrdinalIgnoreCase); static uint _seq;
        /// <summary>잘라내기로 옮기기를 기다리는 것인지 (흐리게 보임). 클립보드가 바뀌면 저절로 풀림</summary>
        public static bool IsCut(string p) => _cut.Count > 0 && _cut.Contains(p) && GetClipboardSequenceNumber() == _seq;
        public static void Put(IEnumerable<VItem> i, bool cut) { var l = i.ToList(); Clipboard.SetDataObject(Data(l, cut), true, 5, 60); _seq = GetClipboardSequenceNumber(); _cut = new HashSet<string>(cut ? l.Select(v => v.Path) : new string[0], StringComparer.OrdinalIgnoreCase); }
        public static (List<string> paths, bool move) Get()
        {
            var d = Clipboard.GetDataObject(); if (d == null) return (new List<string>(), false); var r = new List<string>();
            if (d.GetDataPresent("SwiftHaul.items") && d.GetData("SwiftHaul.items") is string s) r = s.Split('\n').ToList(); else if (d.GetDataPresent(DataFormats.FileDrop)) r = ((string[])d.GetData(DataFormats.FileDrop)).ToList(); else if (d.GetData("Shell IDList Array") is MemoryStream ids) r = Device.FromIdList(ids.ToArray());
            bool mv = false; if (d.GetData("Preferred DropEffect") is MemoryStream m && m.Length >= 4) { var b = new byte[4]; m.Read(b, 0, 4); int v = BitConverter.ToInt32(b, 0); mv = (v & 2) != 0 && (v & 1) == 0; } return (r, mv);
        }
        /// <summary>경로 목록을 항목으로 (폴더인지는 물어봐서)</summary>
        public static List<VItem> Items(IEnumerable<string> paths)
        {
            var r = new List<VItem>();
            foreach (var g in paths.GroupBy(p => Vfs.KindOf(p) == Place.Local ? "" : Vfs.Parent(p)))
            {
                if (g.Key == "") { foreach (var p in g) if (Native.Stat(p, out var d)) { bool dir = (d.Attr & Native.A_DIR) != 0; r.Add(new VItem { Name = Vfs.Title(p), Path = p, Dir = dir, Attr = d.Attr, Size = dir ? -1 : ((long)d.SizeHigh << 32) | d.SizeLow, Time = Vfs.Ft(d.Written) }); } }
                else { var set = new HashSet<string>(g, StringComparer.OrdinalIgnoreCase); r.AddRange(Vfs.List(g.Key, default(CancellationToken)).Where(v => set.Contains(v.Path))); }
            }
            return r;
        }
    }
}

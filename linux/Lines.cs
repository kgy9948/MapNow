// "글자 맞춤" (모양 B): 맞은 글자를 한 세로줄에 세운 목록과, 같은 줄에 맞춘 글 상자. 셈은 ../src/Find/Align.cs (Windows 판과 같음)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using NowKit;
using NowKit.UI;

namespace MapNow.Find
{
    /// <summary>찾은 것 하나 (파일 · 프로그램 · 셈의 답)</summary>
    sealed class Found { public string Kind = "file", Key, Name, Path, Folder = "", Icon = "file"; public bool Dir, Link; public long Size = -1; public uint Time, Attr; public Action Open; public Query Q; }

    static class Ink
    {
        static readonly System.Diagnostics.Stopwatch W = System.Diagnostics.Stopwatch.StartNew(); public static double Now => W.Elapsed.TotalSeconds; public static bool Move => SystemTheme.Motion && !Shot.On;
        public static FormattedText Ft(string s, double size, IBrush b, FontWeight w = FontWeight.Normal) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(NowApp.Font, FontStyle.Normal, w), size, b);
        public static Func<string, float> Ruler(double size) => s => s.Length == 0 ? 0 : (float)Ft(s, size, null).WidthIncludingTrailingWhitespace;
        static (int, int, int) C(IBrush b) => b is ISolidColorBrush s ? (s.Color.R, s.Color.G, s.Color.B) : (0, 0, 0); public static (IBrush fill, IBrush ink) Band() { var (f, i) = Align.Colors(C(T.Surface), C(T.Text), C(T.Accent), C(T.AccentText)); return (new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromRgb((byte)f.Item1, (byte)f.Item2, (byte)f.Item3)), new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromRgb((byte)i.Item1, (byte)i.Item2, (byte)i.Item3))); }
        public static void Icon(DrawingContext c, string name, double x, double y, double z, IBrush b) { var (g, fill) = Ic.Get(name); using (c.PushTransform(Matrix.CreateScale(z / 24, z / 24) * Matrix.CreateTranslation(x, y))) c.DrawGeometry(fill ? b : null, fill ? null : new Pen(b, 2, null, PenLineCap.Round, PenLineJoin.Round), g); }
        /// <summary>긴 경로는 가운데를 줄임</summary>
        public static string Short(string path, double room, double size) { path = KitWindow.Tilde(path); return Align.Path(path.Replace('/', '\\'), (float)room, Ruler(size)).Replace('\\', '/'); }
    }

    sealed class LineList : Control
    {
        List<Found> _l = new(); Query _q; public int Sel { get; private set; } = -1; int _from = -1; public readonly HashSet<int> Picked = new(); double _y; public double RowH = 34; public bool Wide = true, Up = false; public event Action<Found> Opened; public event Action SelChanged; readonly Dictionary<string, Lane> _lanes = new(); readonly Glide _bw = new(); double _typed; bool _fresh, _go, _tick; string _qt; public double Size = 15; public Action<double> Frame; public Action Sized; public string Empty = "";
        public LineList() { Focusable = true; ClipToBounds = true; T.Changed += InvalidateVisual; }
        public IReadOnlyList<Found> Items => _l; public Found Selected => Sel >= 0 && Sel < _l.Count ? _l[Sel] : null; public List<Found> Chosen => Picked.Count > 0 ? Picked.OrderBy(i => i).Where(i => i < _l.Count).Select(i => _l[i]).ToList() : Selected is { } s ? new() { s } : new();
        /// <summary>맞춤 선 (너비의 36%)</summary>
        public double Axis => Math.Round(Bounds.Width * (Wide ? 0.36 : 0.40)); double Right => Wide ? Bounds.Width * 0.66 : Bounds.Width * 0.74; public double Band(double now) => Math.Max(0, _bw.Value(now));
        public void Set(List<Found> l, Query q, bool keep) { string was = Selected?.Key; _l = l; _q = q; string t = q?.Text ?? ""; if (t != _qt || !keep) { if (t != _qt) { _fresh = true; _go = Ink.Move && IsVisible; } _qt = t; if (!keep) { Sel = l.Count > 0 ? 0 : -1; Picked.Clear(); _y = 0; } } if (keep) { Sel = was == null ? Sel : l.FindIndex(x => x.Key == was); if (Sel < 0 && l.Count > 0) Sel = Math.Min(l.Count - 1, 0); Picked.Clear(); } if (!_fresh && !keep) _lanes.Clear(); Clamp(); Wake(); SelChanged?.Invoke(); }
        /// <summary>친 말의 너비가 바뀜 (결과는 조금 뒤에)</summary>
        public void Said(double w) { _typed = w; Aim(); }
        void Aim() { double to = _typed <= 0 ? 0 : Math.Max(_typed, _widest); if (to == _bw.To) { InvalidateVisual(); return; } if (Ink.Move) _bw.Go(to, Ink.Now); else _bw.Jump(to); Wake(); } double _widest;
        void Wake() { InvalidateVisual(); if (_tick || !Ink.Move) { Frame?.Invoke(Ink.Now); return; } _tick = true; TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => { _tick = false; double n = Ink.Now; Frame?.Invoke(n); InvalidateVisual(); if (_bw.Moving(n) || _lanes.Values.Any(l => l.Moving(n)) || _fresh) Wake(); }); if (TopLevel.GetTopLevel(this) == null) _tick = false; }
        double Max => Math.Max(0, _l.Count * RowH - Bounds.Height); void Clamp() => _y = Math.Clamp(_y, 0, Max);
        public void MoveTo(int i, bool range = false, bool toggle = false) { if (_l.Count == 0) return; i = Math.Clamp(i, 0, _l.Count - 1); if (range) { if (_from < 0) _from = Math.Max(0, Sel); Picked.Clear(); for (int k = Math.Min(_from, i); k <= Math.Max(_from, i); k++) Picked.Add(k); } else if (toggle) { if (Picked.Count == 0 && Sel >= 0) Picked.Add(Sel); if (!Picked.Add(i)) Picked.Remove(i); _from = i; } else { Picked.Clear(); _from = i; } Sel = i; if (i * RowH < _y) _y = i * RowH; else if ((i + 1) * RowH > _y + Bounds.Height) _y = (i + 1) * RowH - Bounds.Height; Clamp(); InvalidateVisual(); SelChanged?.Invoke(); }
        public void Step(int d, bool range = false) => MoveTo(Sel + d, range); public int PageRows => Math.Max(1, (int)(Bounds.Height / RowH) - 1); int Hit(Point p) { int i = (int)((p.Y + _y) / RowH); return p.Y >= 0 && i >= 0 && i < _l.Count ? i : -1; } public bool OnRow(Point p) => Hit(p) >= 0;
        protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { double was = _y; _y -= e.Delta.Y * RowH * 3; Clamp(); if (_y != was) { InvalidateVisual(); e.Handled = true; } }
        protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); var p = e.GetCurrentPoint(this); if (p.Position.X > Bounds.Width - 12 && Max > 0) { _bar = true; e.Pointer.Capture(this); Bar(p.Position.Y); return; } int i = Hit(p.Position); if (i < 0) return; Focus(); if (p.Properties.IsRightButtonPressed && Picked.Contains(i)) return; if (e.ClickCount == 2 && p.Properties.IsLeftButtonPressed) { Opened?.Invoke(_l[i]); return; } if (Picked.Contains(i) && e.KeyModifiers == 0) return; MoveTo(i, e.KeyModifiers == KeyModifiers.Shift, e.KeyModifiers == KeyModifiers.Control); }
        bool _bar; void Bar(double y) { _y = Max * Math.Clamp(y / Math.Max(1, Bounds.Height), 0, 1); InvalidateVisual(); } int _hot = -1; protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); if (_bar) { Bar(e.GetPosition(this).Y); return; } int i = Hit(e.GetPosition(this)); if (i != _hot) { _hot = i; InvalidateVisual(); } } protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); if (_bar) { _bar = false; e.Pointer.Capture(null); return; } if (Picked.Count > 0 && e.KeyModifiers == 0 && e.InitialPressMouseButton == MouseButton.Left && Hit(e.GetPosition(this)) is >= 0 and var i && Picked.Contains(i) && Picked.Count > 1) MoveTo(i); } protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _hot = -1; InvalidateVisual(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            bool sh = e.KeyModifiers == KeyModifiers.Shift; if (e.KeyModifiers == 0 || sh) switch (e.Key) { case Key.Down: Step(1, sh); break; case Key.Up: Step(-1, sh); break; case Key.PageDown: Step(PageRows, sh); break; case Key.PageUp: Step(-PageRows, sh); break; case Key.Home: MoveTo(0, sh); break; case Key.End: MoveTo(_l.Count - 1, sh); break; case Key.Enter when !sh: if (Selected is { } s) Opened?.Invoke(s); break; default: base.OnKeyDown(e); return; } else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.A) { for (int i = 0; i < _l.Count; i++) Picked.Add(i); InvalidateVisual(); } else { base.OnKeyDown(e); return; } e.Handled = true;
        }
        protected override Size MeasureOverride(Size a) => new(double.IsInfinity(a.Width) ? 400 : a.Width, double.IsInfinity(a.Height) ? _l.Count * RowH : a.Height); protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); _lanes.Clear(); Clamp(); Sized?.Invoke(); }
        Lane LaneOf(int i, double now, int top, HashSet<string> live)
        {
            var f = _l[i]; live.Add(f.Key); _lanes.TryGetValue(f.Key, out var l); if (l != null && !_fresh && l.Tag == (object)f) return l; string n = f.Name.IsNormalized() ? f.Name : f.Name.Normalize(); var (at, len) = f.Q?.Line(n) ?? _q?.Line(n) ?? (-1, 0); double ax = Axis; var c = Align.Place(n, at, len, (float)(ax - 40), (float)(Right - ax), Ink.Ruler(Size)); bool nw = l == null; l ??= new Lane { Key = f.Key }; l.Tag = f; l.C = c; double d = Math.Min(i - top, 11) * Flow.Step;
            if (_fresh && _go) { if (nw) { l.X.Jump(-Math.Max(0, c.Full - 140)); l.Band.Jump(c.Hit ? 1 : 0); l.A.Jump(0); } l.X.Go(-c.Full, now, d); l.A.Go(1, now, nw ? d : 0); l.Band.Go(c.Hit ? 1 : 0, now); } else { l.X.Jump(-c.Full); l.A.Jump(1); l.Band.Jump(c.Hit ? 1 : 0); } return _lanes[f.Key] = l;
        }
        public override void Render(DrawingContext g)
        {
            var w = Bounds.Width; g.FillRectangle(T.Surface, new Rect(Bounds.Size)); if (_l.Count == 0) { var ft = Ink.Ft(I18n.T(Empty), T.FontSize, T.SubText); g.DrawText(ft, new Point((w - ft.Width) / 2, Math.Min(Bounds.Height / 2, 60))); } double now = Ink.Now; int a = (int)(_y / RowH), b = Math.Min(_l.Count, (int)((_y + Bounds.Height) / RowH) + 1); var live = new HashSet<string>(); var vis = new List<(int i, Lane l, double y)>(); _widest = 0; for (int i = a; i < b; i++) { var l = LaneOf(i, now, a, live); if (l.C.Hit) _widest = Math.Max(_widest, l.C.Band); vis.Add((i, l, i * RowH - _y)); }
            foreach (var k in _lanes.Keys.Where(k => !live.Contains(k)).ToList()) _lanes.Remove(k); bool first = _fresh; _fresh = false; double to = _typed <= 0 ? 0 : Math.Max(_typed, _widest); if (to != _bw.To) { if (Ink.Move && first) _bw.Go(to, now); else _bw.Jump(to); Avalonia.Threading.Dispatcher.UIThread.Post(Wake); } double ax = Axis, bw = Math.Round(Band(now));
            foreach (var (i, l, y) in vis)
            {
                var f = _l[i]; bool on = i == Sel || Picked.Contains(i); if (on || i == _hot) g.FillRectangle(on ? T.Marker : T.Hover, new Rect(0, y, w, RowH)); if (i == Sel) g.FillRectangle(T.Accent, new Rect(0, y + 4, 3, RowH - 8)); double al = l.A.Value(now), x = ax + l.Left(now); using (g.PushOpacity(al)) { using (g.PushClip(new Rect(0, y, Right, RowH))) { Ink.Icon(g, f.Icon, Math.Max(12, x - 27), y + (RowH - 18) / 2, 18, f.Dir ? T.Accent : T.SubText); Title(g, l, x, y, T.Text); } Rest(g, f, y); }
            }
            if (bw > 0 && vis.Count > 0 && _typed > 0)
            {
                var (fill, ink) = Ink.Band(); foreach (var (i, l, y) in vis) { double k = l.Band.Value(now); if (k <= 0) continue; double r = Math.Round(bw * k); g.FillRectangle(fill, new Rect(ax, y, r, RowH + 0.5)); using (g.PushClip(new Rect(ax, y, r, RowH))) using (g.PushOpacity(l.A.Value(now))) Title(g, l, ax + l.Left(now), y, ink); }
            }
            if (Max > 0) { double h = Math.Max(30, Bounds.Height * Bounds.Height / (_l.Count * RowH)), y = (Bounds.Height - h) * _y / Max; g.DrawRectangle(T.InputBorder, null, new Rect(w - 8, y, 5, h), 2.5, 2.5); }
        }
        void Title(DrawingContext g, Lane l, double x, double y, IBrush b) { var ft = Ink.Ft(l.C.Text, Size, b); g.DrawText(ft, new Point(x, y + (RowH - ft.Height) / 2)); }
        void Rest(DrawingContext g, Found f, double y)
        {
            double x = Right + 14, w = Bounds.Width, end = w - 14; void Put(string s, double l, double r, bool right) { if (s.Length == 0 || r - l < 20) return; var t = Ink.Ft(s, T.Small, T.SubText); g.DrawText(t, new Point(right ? r - t.Width : l, y + (RowH - t.Height) / 2)); }
            if (Wide && w > 760) { Put(f.Time == 0 ? "" : Index.Time(f.Time).ToString("yyyy-MM-dd HH:mm"), end - 110, end, true); end -= 124; } if (Wide && w > 620) { Put(f.Dir || f.Size < 0 ? "" : Kit.Size(f.Size), end - 70, end, true); end -= 84; } if (end - x > 30) Put(Ink.Short(f.Folder, end - x, T.Small), x, end, false);
        }
    }

    /// <summary>글자 맞춤의 글 상자: 친 말이 목록의 맞춤 선에 오도록 옆으로 밀리고, 띠 안의 글자는 뒤집힌 색</summary>
    sealed class LineField : Panel
    {
        public readonly TextBox Box; readonly LineList _list; readonly Over _o; TextPresenter _tp; Query _q; readonly QOpt _opt; public event Action Said; public double Size => Box.FontSize;
        public LineField(LineList list, QOpt opt, double size, string hint)
        {
            _list = list; _opt = opt; ClipToBounds = true; Box = new TextBox { FontSize = size, FontFamily = NowApp.Font, Background = T.Clear, BorderThickness = new Thickness(0), Padding = new Thickness(0), Foreground = T.Text, CaretBrush = T.Accent, VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, MinWidth = 60, SelectionBrush = T.Accent, SelectionForegroundBrush = T.AccentText, AcceptsReturn = false, Resources = { ["TextControlBackgroundFocused"] = T.Clear, ["TextControlBackgroundPointerOver"] = T.Clear, ["TextControlBorderThemeThicknessFocused"] = new Thickness(0) } };
            _o = new Over(this) { IsHitTestVisible = false }; Hint = hint; Children.Add(Box); Children.Add(_o); Background = T.Surface; Box.TemplateApplied += (s, e) => { _tp = e.NameScope.Find<TextPresenter>("PART_TextPresenter"); if (_tp != null) _tp.PropertyChanged += (s2, e2) => { if (e2.Property == TextPresenter.PreeditTextProperty) Go(); }; }; Box.PropertyChanged += (s, e) => { if (e.Property == TextBox.TextProperty) Go(); else if (e.Property == TextBox.CaretIndexProperty) Lay(); }; _list.Frame += _ => _o.InvalidateVisual(); _list.Sized += () => { _tw = -1; Lay(); }; PointerPressed += (s, e) => Box.Focus();
        }
        public string Hint;
        /// <summary>한글을 짓는 중인 글자까지 (입력기가 아직 넘기지 않은 것)</summary>
        public string Text { get { string t = Box.Text ?? "", p = _tp?.PreeditText; return string.IsNullOrEmpty(p) ? t : t.Insert(Math.Clamp(Box.CaretIndex, 0, t.Length), p); } set => Box.Text = value; }
        void Go() { Lay(); Said?.Invoke(); }
        protected override Size ArrangeOverride(Size s) { var r = base.ArrangeOverride(s); Lay(); return r; }
        void Lay()
        {
            string t = Text; try { _q = Query.Parse(t, _opt); } catch (QueryError) { } var w = Ink.Ruler(Size); var (at, len) = _q?.Word ?? (-1, 0); if (at < 0 || at + len > t.Length) { at = 0; len = 0; } double ax = _list.Axis; float before = w(t.Substring(0, at)), caret = w(t.Substring(0, Math.Clamp(Box.CaretIndex + (_tp?.PreeditText?.Length ?? 0), 0, t.Length))); _x = ax + Align.Field(before, caret, (float)Math.Max(20, ax - 48), (float)Math.Max(40, Bounds.Width - ax - 16)); _b = _x + before; _t = t.Substring(at, len); var m = new Thickness(Math.Round(_x), 0, 0, 0); if (Box.Margin != m) Box.Margin = m; Box.Width = Math.Max(60, w(t) + 24); double tw = len == 0 ? 0 : w(_t); if (tw != _tw) { _tw = tw; _list.Said(tw); } _o.InvalidateVisual();
        }
        double _x, _b, _tw = -1; string _t = "";
        sealed class Over : Control
        {
            readonly LineField _f; public Over(LineField f) { _f = f; }
            public override void Render(DrawingContext g)
            {
                double h = Bounds.Height; if (_f.Text.Length == 0) { var ht = Ink.Ft(I18n.T(_f.Hint), _f.Size, T.SubText); g.DrawText(ht, new Point(_f._list.Axis + 4, (h - ht.Height) / 2)); return; } if (_f._t.Length == 0) return; double bw = Math.Round(Math.Max(_f._list.Band(Ink.Now), 0)); if (bw <= 0) return; var (fill, ink) = Ink.Band(); var r = new Rect(Math.Round(_f._b), 6, bw, h - 6); g.FillRectangle(fill, r); var ft = Ink.Ft(_f._t, _f.Size, ink); using (g.PushClip(r)) g.DrawText(ft, new Point(_f._b, (h - ft.Height) / 2));
            }
        }
    }
}

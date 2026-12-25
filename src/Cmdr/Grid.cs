// 파일 목록 컨트롤 (직접 그림 — 수십만 줄도 바로). 자세히 · 여러 줄 · 그림 보기, 표시(여러 개 고르기) · 커서 · 끌어서 놓기 · 이름 바꾸기 칸
// 키보드는 파일 관리자식: 화살표는 커서만 옮기고, Space · Insert 로 표시. 마우스는 탐색기식: 누르면 그것만, Ctrl · Shift 로 여러 개.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    public enum GridView { Details, Brief, Thumbs }

    /// <summary>열 하나: 무엇을 보일지 + 정렬 값</summary>
    public sealed class GCol
    {
        public string Id, Title; public int Width; public bool Right;
        public Func<VItem, string> Text; public Func<VItem, IComparable> Key;
        public static readonly GCol[] All =
        {
            new GCol { Id = "name", Title = "이름", Width = 280, Text = v => v.Name, Key = null },
            new GCol { Id = "ext", Title = "확장자", Width = 64, Text = v => v.Ext, Key = v => v.Ext },
            new GCol { Id = "size", Title = "크기", Width = 88, Right = true, Text = v => v.Up ? "" : v.Size >= 0 ? Kit.Size(v.Size) : v.Dir ? "" : "", Key = v => v.Size },
            new GCol { Id = "bytes", Title = "바이트", Width = 110, Right = true, Text = v => v.Size >= 0 ? v.Size.ToString("N0") : "", Key = v => v.Size },
            new GCol { Id = "time", Title = "수정한 날짜", Width = 128, Text = v => D(v.Time), Key = v => v.Time },
            new GCol { Id = "created", Title = "만든 날짜", Width = 128, Text = v => D(v.Created), Key = v => v.Created },
            new GCol { Id = "accessed", Title = "접근한 날짜", Width = 128, Text = v => D(v.Accessed), Key = v => v.Accessed },
            new GCol { Id = "attr", Title = "속성", Width = 62, Text = v => AttrText(v.Attr), Key = v => v.Attr },
            new GCol { Id = "type", Title = "종류", Width = 130, Text = v => v.Dir ? I18n.T("폴더") : Icons.TypeName(v), Key = v => Icons.TypeName(v) },
            new GCol { Id = "extra", Title = "내용", Width = 220, Text = v => v.Extra ?? "", Key = v => v.Extra ?? "" },
            new GCol { Id = "cloud", Title = "OneDrive", Width = 100, Text = Cloud.Text, Key = v => Cloud.State(v) },
        }; public static readonly GCol[] Meta = Props.All.Select(d => new GCol { Id = d.Id, Title = d.Title, Width = d.W, Right = d.Kind == 'n' || d.Kind == 'l', Prop = d, Text = v => Props.Text(d, Props.Get(v, d)), Key = v => (IComparable)Props.Get(v, d, true) }).ToArray();
        public Props.Def Prop; public static readonly GCol[] Every = All.Concat(Meta).ToArray();
        public static string D(DateTime t) => t.Year < 1902 ? "" : t.ToString("yyyy-MM-dd HH:mm");
        public static string AttrText(uint a) => (a == 0 ? "" : ((a & 1) != 0 ? "R" : "") + ((a & 2) != 0 ? "H" : "") + ((a & 4) != 0 ? "S" : "") + ((a & 0x20) != 0 ? "A" : "") + ((a & 0x800) != 0 ? "C" : "") + ((a & 0x4000) != 0 ? "E" : "") + ((a & 0x400) != 0 ? "L" : ""));
    }

    /// <summary>묶는 기준</summary>
    public sealed class Grouping
    {
        public string Id, Title; public Func<VItem, string> Name; public Func<VItem, long> Order; public bool ByName;
        static int When(DateTime t) { var d = DateTime.Today; if (t.Year < 1902) return 99; if (t >= d) return 0; if (t >= d.AddDays(-1)) return 1; if (t >= d.AddDays(-(int)d.DayOfWeek)) return 2; if (t >= d.AddDays(-(int)d.DayOfWeek - 7)) return 3; if (t.Year == d.Year && t.Month == d.Month) return 4; var m = d.AddDays(1 - d.Day).AddMonths(-1); if (t >= m) return 5; return t.Year == d.Year ? 6 : 7; }
        static readonly string[] Days = { "오늘", "어제", "이번 주", "지난주", "이번 달", "지난달", "올해" }, Sizes = { "비어 있음", "아주 작음 (16 KB 까지)", "작음 (1 MB 까지)", "보통 (128 MB 까지)", "큼 (1 GB 까지)", "아주 큼 (1 GB 넘음)" }; static int Sz(long n) => n <= 0 ? 0 : n <= 16384 ? 1 : n <= 1 << 20 ? 2 : n <= 128 << 20 ? 3 : n <= 1 << 30 ? 4 : 5;
        public static readonly Grouping[] All = { new Grouping { Id = "type", Title = "종류", Name = v => v.Dir ? "폴더" : Icons.TypeName(v) is string s && s.Length > 0 ? s : v.Ext.Length > 0 ? v.Ext.ToUpperInvariant() : "확장자 없음", Order = v => v.Dir ? 0 : 1, ByName = true }, new Grouping { Id = "time", Title = "수정한 날짜", Name = v => When(v.Time) is int k && k < 7 ? Days[k] : v.Time.Year < 1902 ? "날짜 없음" : v.Time.Year + "", Order = v => When(v.Time) is int k && k < 7 ? k : 10000 - v.Time.Year }, new Grouping { Id = "size", Title = "크기", Name = v => v.Dir && v.Size < 0 ? "폴더" : Sizes[Sz(v.Size)], Order = v => v.Dir && v.Size < 0 ? -1 : 5 - Sz(v.Size) }, new Grouping { Id = "name", Title = "이름 첫 글자", Name = v => First(v.Name), Order = v => 0, ByName = true } };
        static string First(string n) { if (n.Length == 0) return "#"; char c = char.ToUpperInvariant(n[0]); if (c >= 0xAC00 && c <= 0xD7A3) return "ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎ"[(c - 0xAC00) / 588].ToString(); return char.IsLetter(c) ? c.ToString() : char.IsDigit(c) ? "0 – 9" : "#"; }
        public static Grouping Of(string id) => All.FirstOrDefault(g => g.Id == id);
    }

    /// <summary>자연스러운 이름 순서 (2 &lt; 10)</summary>
    public sealed class NameOrder : IComparer<string>
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
        public static readonly NameOrder I = new NameOrder();
        public int Compare(string a, string b) => StrCmpLogicalW(a ?? "", b ?? "");
    }

    public sealed class FileGrid : Control
    {
        List<VItem> _all = new List<VItem>(), _v = new List<VItem>();
        public readonly HashSet<VItem> Marked = new HashSet<VItem>();
        int _cur, _anchor, _top; bool _drag, _band; Point _down; int _hot = -1;
        Rectangle _bandRect; HashSet<VItem> _bandBase;
        readonly VScrollBar _sb = new VScrollBar { Dock = DockStyle.Right, Visible = false, TabStop = false };
        public GridView View = GridView.Details;
        public List<(GCol col, int w)> Cols = new List<(GCol, int)>();
        public string SortBy = "name"; public bool Desc;
        public bool DirsFirst = true, Active, Grouped;
        public string Empty = "";
        string _filter = "";
        public Func<VItem, bool> Extra;
        /// <summary>비교 결과처럼 줄 색을 덧입힐 때</summary>
        public Func<VItem, Color?> Tint; /// <summary>곳에 따라 다른 열 이름 (휴지통: 지운 날짜)</summary>
        public Func<GCol, string> HeadText;

        public event Action<VItem> Open; public event Action CursorMoved, MarksChanged, Took, LayoutChanged;
        public event Action<Point> Menu; public event Action<string[], VItem, DragDropEffects> Dropped;
        public event Action<VItem, string> Renamed;
        public Func<IEnumerable<VItem>, IDataObject> DragData;

        public FileGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            var t = T.Cur; BackColor = t.Surface; ForeColor = t.Text; Font = t.Font; AllowDrop = true; TabStop = true;
            Controls.Add(_sb);
            _sb.ValueChanged += (s, e) => { if (_top != _sb.Value) { _top = _sb.Value; EndRename(true); Invalidate(); } };
            _sb.HandleCreated += (s, e) => { if (T.Cur.Dark) SetWindowTheme(_sb.Handle, "DarkMode_Explorer", null); };
            Icons.Ready += OnIcons;
        }
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string a, string b);
        protected override void Dispose(bool d) { if (d) Icons.Ready -= OnIcons; base.Dispose(d); }
        int _iq;
        void OnIcons() { if (!IsHandleCreated || Interlocked.Exchange(ref _iq, 1) == 1) return; try { BeginInvoke(new Action(() => { _iq = 0; Invalidate(); })); } catch { _iq = 0; } }

        // ── 내용 ──
        public IReadOnlyList<VItem> Items => _v;
        public IReadOnlyList<VItem> AllItems => _all;
        public VItem Current => _cur >= 0 && _cur < _v.Count ? _v[_cur] : null;
        public int CursorIndex => _cur;
        public string Filter { get => _filter; set { _filter = value ?? ""; Apply(true); } }

        public void SetItems(IEnumerable<VItem> items, string cursorName, bool keepMarks)
        {
            EndRename(false);
            var marked = keepMarks ? new HashSet<string>(Marked.Select(m => m.Path), StringComparer.OrdinalIgnoreCase) : null;
            string cur = cursorName ?? (keepMarks ? Current?.Name : null); int old = _cur;
            var sizes = keepMarks ? _all.Where(x => x.Dir && x.Size >= 0).GroupBy(x => x.Path).ToDictionary(g => g.Key, g => g.First().Size) : null;
            _all = items.ToList(); Marked.Clear();
            if (sizes != null) foreach (var x in _all) if (x.Dir && x.Size < 0 && sizes.TryGetValue(x.Path, out var n)) x.Size = n;
            if (marked != null) foreach (var x in _all) if (marked.Contains(x.Path)) Marked.Add(x);
            Apply(false);
            int i = cur != null ? _v.FindIndex(x => string.Equals(x.Name, cur, StringComparison.OrdinalIgnoreCase)) : -1;
            if (i < 0 && keepMarks) i = Math.Min(old, _v.Count - 1);
            if (!keepMarks) _top = 0;
            SetCursor(Math.Max(0, i), false);
            MarksChanged?.Invoke();
        }

        public void Apply(bool keep)
        {
            var cur = Current;
            IEnumerable<VItem> q = _all;
            if (_filter.Length > 0) { var m = Match.Compile(_filter); q = q.Where(v => v.Up || m(v.Name)); }
            if (Extra != null) q = q.Where(v => v.Up || Extra(v));
            _v = Sort(q.ToList());
            if (keep) { _cur = cur != null ? Math.Max(0, _v.IndexOf(cur)) : 0; Marked.RemoveWhere(m => !_v.Contains(m) && _filter.Length > 0 && _v.Count < 5000); }
            Heads_(); Bars(); EnsureVisible(); Invalidate(); if (keep) MarksChanged?.Invoke();
        }
        // ── 묶기: 묶음 제목이 한 줄씩 차지함 (자세히 보기에서) ──
        public Grouping Group; public string GroupId { get => Group?.Id ?? ""; set => Group = Grouping.Of(value); } List<(int at, string name, int n)> _heads = new List<(int, string, int)>();
        void Heads_() { _heads.Clear(); if (Group == null || View != GridView.Details) return; string last = null; for (int i = 0; i < _v.Count; i++) { if (_v[i].Up) continue; var n = Group.Name(_v[i]); if (n != last) { _heads.Add((i, n, 0)); last = n; } var h = _heads[_heads.Count - 1]; _heads[_heads.Count - 1] = (h.at, h.name, h.n + 1); } }
        /// <summary>항목 i 가 놓일 줄 · 그 줄의 항목 (제목이면 -1 - 묶음 번호)</summary>
        int LineOf(int i) { if (_heads.Count == 0) return i / PerRow; int k = 0; while (k < _heads.Count && _heads[k].at <= i) k++; return i + k; }
        int AtLine(int line) { if (_heads.Count == 0) return line * PerRow; for (int k = _heads.Count - 1; k >= 0; k--) { int l = _heads[k].at + k; if (line == l) return -1 - k; if (line > l) return line - k - 1; } return line; }
        List<VItem> Sort(List<VItem> l)
        {
            var c = GCol.Every.FirstOrDefault(x => x.Id == SortBy) ?? GCol.All[0]; int s = Desc ? -1 : 1; var gc = Group; Dictionary<VItem, IComparable> pk = null; if (c.Prop != null) { pk = new Dictionary<VItem, IComparable>(); foreach (var v in l) if (!v.Up) pk[v] = c.Key(v); }   // 속성 값은 한 번만 읽음
            int Cmp(VItem a, VItem b)
            {
                if (a.Up != b.Up) return a.Up ? -1 : 1;
                if (gc != null) { int q = gc.Order(a).CompareTo(gc.Order(b)); if (q == 0 && gc.ByName) q = NameOrder.I.Compare(gc.Name(a), gc.Name(b)); if (q != 0) return q; }
                if (DirsFirst && a.Dir != b.Dir) return a.Dir ? -1 : 1;
                int r = 0; if (pk != null) { IComparable x = pk[a], y = pk[b]; if (x == null != (y == null)) return x == null ? 1 : -1; if (x != null) { r = Comparer<object>.Default.Compare(x, y) * s; if (r != 0) return r; } return NameOrder.I.Compare(a.Name, b.Name); }
                if (c.Key != null) { r = Comparer<object>.Default.Compare(c.Key(a), c.Key(b)) * s; if (r != 0) return r; return NameOrder.I.Compare(a.Name, b.Name); }
                r = NameOrder.I.Compare(a.Name, b.Name); return r * s;
            }
            l.Sort((a, b) => { int r = Cmp(a, b); return r != 0 ? r : string.CompareOrdinal(a.Path, b.Path); });
            return l;
        }
        public void SortOn(string id) { if (SortBy == id) Desc = !Desc; else { SortBy = id; Desc = id == "size" || id == "bytes" || id == "time" || id == "created"; } Apply(true); LayoutChanged?.Invoke(); }

        /// <summary>일할 대상: 표시한 것, 없으면 커서 (.. 은 빼고)</summary>
        public List<VItem> Targets() { var l = Marked.Count > 0 ? _v.Where(Marked.Contains).ToList() : new List<VItem>(); if (l.Count == 0 && Current != null && !Current.Up) l.Add(Current); return l; }
        public void Mark(Func<VItem, bool> f, bool on) { foreach (var v in _v) if (!v.Up && f(v)) { if (on) Marked.Add(v); else Marked.Remove(v); } Invalidate(); MarksChanged?.Invoke(); }
        public void SetMarks(IEnumerable<VItem> l) { Marked.Clear(); foreach (var v in l) if (!v.Up) Marked.Add(v); Invalidate(); MarksChanged?.Invoke(); }
        public void Invert(bool dirs) { foreach (var v in _v) if (!v.Up && (dirs || !v.Dir)) if (!Marked.Remove(v)) Marked.Add(v); Invalidate(); MarksChanged?.Invoke(); }

        // ── 배치 ──
        /// <summary>손가락으로 누르기 쉬운 넓은 줄 · 항목마다 고르는 칸</summary>
        public static bool Roomy { get => Kit.GetBool("fm.touch", false); set => Kit.Set("fm.touch", value); } public static bool Checks { get => Kit.GetBool("fm.checks", false); set => Kit.Set("fm.checks", value); }
        int CheckW => Checks ? T.Dpi(Roomy ? 34 : 24) : 0; Rectangle CheckAt(int i) { var r = Cell(i); int z = T.Dpi(Roomy ? 20 : 15); return new Rectangle(r.X + T.Dpi(8), View == GridView.Thumbs ? r.Y + T.Dpi(6) : r.Y + (r.Height - z) / 2, z, z); }
        bool OnCheck(int i, Point p) { if (!Checks || i < 0 || _v[i].Up) return false; var r = CheckAt(i); r.Inflate(T.Dpi(7), View == GridView.Thumbs ? T.Dpi(7) : RowH / 2); return r.Contains(p); }
        void Tick_(Graphics g, Rectangle r, bool? on) { var t = T.Cur; using (var p = Theme.RoundRect(r, T.Dpi(3))) { using (var b = new SolidBrush(on != false ? t.Accent : t.Input)) g.FillPath(b, p); if (on == false) using (var n = new Pen(t.InputBorder)) g.DrawPath(n, p); } if (on != false) using (var f = new Font("Segoe MDL2 Assets", r.Height * 72f / g.DpiY * 0.62f)) TextRenderer.DrawText(g, on == true ? "\uE73E" : "\uE738", f, r, t.AccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }
        /// <summary>화면을 손가락으로 끈 만큼(점) 굴림. 남은 것은 모아 둠</summary>
        public void Pan(int px) { _pan += px; int n = _pan / RowH; if (n == 0) return; _pan -= n * RowH; _top = Math.Max(0, Math.Min(Math.Max(0, RowCount - PageRows), _top - n)); Bars(); Invalidate(); } int _pan; readonly TouchPan _tp = new TouchPan(); protected override void WndProc(ref Message m) { if (_tp.Take(ref m, Pan, () => { _pan = 0; _drag = _rdrag = _band = false; })) return; base.WndProc(ref m); }
        public int RowH => View == GridView.Thumbs ? T.Dpi(Thumb) + T.Fh(44) : T.Fh(Roomy ? 40 : 26);
        public static int Thumb { get => (int)Kit.GetNum("fm.thumb", 112); set => Kit.Set("fm.thumb", Math.Max(64, Math.Min(256, value))); }
        int HeadH => View == GridView.Details ? T.Fh(26) : 0;
        int ItemW => View == GridView.Thumbs ? T.Dpi(Thumb) + T.Dpi(24) : T.Dpi(230);
        int AreaW => Math.Max(1, ClientSize.Width - (_sb.Visible ? _sb.Width : 0));
        int PerRow => View == GridView.Details ? 1 : Math.Max(1, AreaW / ItemW);
        int PageRows => Math.Max(1, (ClientSize.Height - HeadH) / RowH);
        int RowCount => (_v.Count + PerRow - 1) / PerRow + _heads.Count;
        void Bars()
        {
            bool need = RowCount > PageRows;
            if (_sb.Visible != need) _sb.Visible = need;
            int max = Math.Max(0, RowCount - PageRows); if (_top > max) _top = max;
            if (need) { _sb.Maximum = RowCount - 1; _sb.LargeChange = PageRows; _sb.SmallChange = 1; if (_sb.Value != _top) _sb.Value = Math.Min(_top, Math.Max(0, _sb.Maximum - _sb.LargeChange + 1)); }
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Bars(); }
        Rectangle Cell(int i)
        {
            int row = LineOf(i) - _top, col = i % PerRow, w = View == GridView.Details ? AreaW : AreaW / PerRow;
            return new Rectangle(col * w, HeadH + row * RowH, w, RowH);
        }
        int HitItem(Point p)
        {
            if (p.Y < HeadH || p.X >= AreaW) return -1;
            int row = (p.Y - HeadH) / RowH + _top, w = View == GridView.Details ? AreaW : AreaW / PerRow, col = Math.Min(PerRow - 1, p.X / Math.Max(1, w)), i = _heads.Count > 0 ? AtLine(row) : row * PerRow + col;
            return i >= 0 && i < _v.Count ? i : -1;
        }
        void EnsureVisible() { int r = LineOf(_cur); if (r < _top) _top = _heads.Any(h => h.at == _cur) ? r - 1 : r; else if (r >= _top + PageRows) _top = r - PageRows + 1; if (_top < 0) _top = 0; Bars(); }
        void SetCursor(int i, bool notify = true) { if (_v.Count == 0) { _cur = 0; Invalidate(); if (notify) CursorMoved?.Invoke(); return; } _cur = Math.Max(0, Math.Min(_v.Count - 1, i)); EnsureVisible(); Invalidate(); CursorMoved?.Invoke(); }
        public bool GoTo(string name) { int i = _v.FindIndex(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)); if (i < 0) return false; _anchor = i; SetCursor(i); return true; }
        public void GoIndex(int i) { _anchor = i; SetCursor(i); }

        // ── 열 ──
        int NameW(int total) { int used = Cols.Where(c => c.col.Id != "name").Sum(c => T.Dpi(c.w)); return Math.Max(T.Dpi(120), total - used); }
        IEnumerable<(GCol col, Rectangle r, int i)> ColRects()
        {
            int x = 0, nw = NameW(AreaW);
            for (int i = 0; i < Cols.Count; i++) { int w = Cols[i].col.Id == "name" ? nw : T.Dpi(Cols[i].w); yield return (Cols[i].col, new Rectangle(x, 0, w, HeadH), i); x += w; }
        }
        int _sizing = -1, _sizeX, _sizeW;
        int HitEdge(Point p) { if (p.Y >= HeadH) return -1; foreach (var (c, r, i) in ColRects()) { if (c.Id != "name" && Math.Abs(p.X - r.Left) <= T.Dpi(4)) return i; } return -1; }

        // ── 그리기 ──
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(t.Surface);
            const TextFormatFlags F = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            if (_v.Count == 0) TextRenderer.DrawText(g, I18n.T(_filter.Length > 0 ? "거르기에 맞는 항목이 없습니다" : Empty), t.Font, new Rectangle(T.Dpi(20), HeadH, AreaW - T.Dpi(40), Height - HeadH), t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            int first = _top * PerRow, last = Math.Min(_v.Count, (_top + PageRows + 1) * PerRow); if (_heads.Count > 0) { first = -1; last = -1; for (int l = _top; l <= _top + PageRows + 1 && l < RowCount; l++) { int a = AtLine(l); if (a >= 0) { if (first < 0) first = a; last = a + 1; } else { var h = _heads[-1 - a]; var hr = new Rectangle(0, HeadH + (l - _top) * RowH, AreaW, RowH); TextRenderer.DrawText(g, I18n.T(h.name) + "  (" + h.n + ")", t.Bold, new Rectangle(T.Dpi(10), hr.Y, hr.Width - T.Dpi(20), hr.Height), t.Accent, F); using (var p = new Pen(t.Border)) g.DrawLine(p, T.Dpi(10), hr.Bottom - 2, hr.Width - T.Dpi(10), hr.Bottom - 2); } } if (first < 0) first = last = 0; }
            var cols = View == GridView.Details ? ColRects().ToList() : null;
            for (int i = first; i < last; i++)
            {
                var v = _v[i]; var r = Cell(i); bool mk = Marked.Contains(v), cur = i == _cur;
                Color bg = t.Surface; if (View == GridView.Details && i % 2 == 1) bg = Kit.Mix(t.Surface, t.Surface2, 0.45);
                var tint = Tint?.Invoke(v); if (tint != null) bg = Kit.Mix(bg, tint.Value, t.Dark ? 0.28 : 0.16);
                if (mk) bg = Kit.Mix(t.Surface, t.Accent, t.Dark ? 0.34 : 0.2); else if (cur && Active) bg = Kit.Mix(bg, t.Accent, t.Dark ? 0.14 : 0.08); else if (i == _hot) bg = Kit.Mix(bg, t.Text, 0.04);
                var cr = View == GridView.Details ? r : Rectangle.Inflate(r, -T.Dpi(2), -T.Dpi(1));
                using (var b = new SolidBrush(bg)) g.FillRectangle(b, cr);
                Color fg = v.Up ? t.SubText : Rules.ColorOf(v) ?? t.Text; bool cutv = ClipX.IsCut(v.Path); if (v.Hidden && Rules.ColorOf(v) == null) fg = t.SubText; if (cutv) fg = Kit.Mix(t.Surface, fg, 0.5);
                var font = v.Dir ? t.Bold : t.Font;
                if (View == GridView.Thumbs)
                {
                    int ts = T.Dpi(Thumb); var ir = new Rectangle(r.X + (r.Width - ts) / 2, r.Y + T.Dpi(4), ts, ts);
                    var im = Icons.Thumb(v, ts);
                    if (im != null) { var s = Fit(im.Size, ir); g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(im, s); }
                    else { var ic = Icons.Get(v, true); if (ic != null) { int z = Math.Min(ts, T.Dpi(48)); g.DrawImage(ic, ir.X + (ts - z) / 2, ir.Y + (ts - z) / 2, z, z); } }
                    TextRenderer.DrawText(g, v.Name, t.Font, new Rectangle(r.X + T.Dpi(6), ir.Bottom + T.Dpi(3), r.Width - T.Dpi(12), T.Fh(36)), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
                }
                else
                {
                    int isz = T.Dpi(18), pad = T.Dpi(8);
                    void NameCell(Rectangle c)
                    {
                        if (Checks) { if (!v.Up) Tick_(g, CheckAt(i), mk); c = new Rectangle(c.X + CheckW, c.Y, c.Width - CheckW, c.Height); }
                        var ic = Icons.Get(v, false); var ir = new Rectangle(c.X + pad, c.Y + (c.Height - isz) / 2, isz, isz); if (ic != null) { if (cutv || v.Hidden) Icons.Faint(g, ic, ir); else g.DrawImage(ic, ir); }
                        if (v.Link) TextRenderer.DrawText(g, "↗", t.Small, new Point(c.X + pad - T.Dpi(3), c.Y + c.Height / 2), t.Accent);
                        int away = Cloud.Online(v) ? T.Dpi(20) : 0; TextRenderer.DrawText(g, v.Name, font, new Rectangle(c.X + pad + isz + T.Dpi(7), c.Y, c.Width - pad - isz - T.Dpi(10) - away, c.Height), fg, F); if (away > 0) using (var f = new Font("Segoe MDL2 Assets", T.Pt(8f))) TextRenderer.DrawText(g, "\uE753", f, new Rectangle(c.Right - away, c.Y, away, c.Height), t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }
                    if (View == GridView.Brief) NameCell(r);
                    else foreach (var (c, hr, ci) in cols)
                    {
                        var cell = new Rectangle(hr.X, r.Y, hr.Width, r.Height);
                        if (c.Id == "name") { NameCell(cell); continue; }
                        if (c.Id == "size" && v.Bar >= 0) { var br = new Rectangle(cell.X + pad, cell.Y + cell.Height - T.Dpi(6), cell.Width - pad * 2, T.Dpi(3)); using (var b = new SolidBrush(t.Border)) g.FillRectangle(b, br); br.Width = (int)(br.Width * v.Bar); using (var b = new SolidBrush(v.Bar > 0.92 ? t.Danger : t.Accent)) g.FillRectangle(b, br); }
                        TextRenderer.DrawText(g, c.Text(v), t.Font, new Rectangle(cell.X + pad / 2, cell.Y, cell.Width - pad, cell.Height), mk ? t.Text : t.SubText, F | (c.Right ? TextFormatFlags.Right : TextFormatFlags.Left));
                    }
                }
                if (Checks && View == GridView.Thumbs && !v.Up) Tick_(g, CheckAt(i), mk);
                if (mk) using (var b = new SolidBrush(t.Accent)) g.FillRectangle(b, cr.X, cr.Y, T.Dpi(3), cr.Height);
                if (cur) using (var p = new Pen(Active ? t.Accent : t.InputBorder)) { if (!Active) p.DashStyle = DashStyle.Dot; g.DrawRectangle(p, cr.X, cr.Y, cr.Width - 1, cr.Height - 1); }
                if (i == _dropAt) using (var p = new Pen(t.Accent, 2)) g.DrawRectangle(p, cr.X + 1, cr.Y + 1, cr.Width - 3, cr.Height - 3);
            }
            if (View == GridView.Details)
            {
                using (var b = new SolidBrush(t.Surface2)) g.FillRectangle(b, 0, 0, Width, HeadH);
                foreach (var (c, hr, _) in cols)
                {
                    int hx = c.Id == "name" ? CheckW : 0; if (hx > 0) { int z = T.Dpi(15); Tick_(g, new Rectangle(hr.X + T.Dpi(8), (HeadH - z) / 2, z, z), Marked.Count == 0 ? false : Marked.Count >= _v.Count(x => !x.Up) ? true : (bool?)null); }
                    bool s = c.Id == SortBy; TextRenderer.DrawText(g, I18n.T(HeadText?.Invoke(c) ?? c.Title) + (s ? (Desc ? "  ▾" : "  ▴") : ""), t.Small, new Rectangle(hr.X + T.Dpi(8) + hx, 0, hr.Width - T.Dpi(12) - hx, HeadH), s ? t.Accent : t.SubText, F | (c.Right ? TextFormatFlags.Right : TextFormatFlags.Left));
                    if (hr.X > 0) using (var p = new Pen(t.Border)) g.DrawLine(p, hr.X, T.Dpi(6), hr.X, HeadH - T.Dpi(6));
                }
                using (var p = new Pen(t.Border)) g.DrawLine(p, 0, HeadH - 1, Width, HeadH - 1);
            }
            if (_band && _bandRect.Width > 2) { using (var b = new SolidBrush(Color.FromArgb(40, t.Accent))) g.FillRectangle(b, _bandRect); using (var p = new Pen(t.Accent)) g.DrawRectangle(p, _bandRect); }
            if (_dropAt == -2) using (var p = new Pen(t.Accent, 2)) g.DrawRectangle(p, 1, 1, Width - 3, Height - 3);
            if (_quick.Length > 0) { string q = "🔎 " + _quick; var sz = TextRenderer.MeasureText(q, t.Bold); var qr = new Rectangle(T.Dpi(10), Height - sz.Height - T.Dpi(20), sz.Width + T.Dpi(20), sz.Height + T.Dpi(10)); using (var b = new SolidBrush(t.Accent)) g.FillRectangle(b, qr); TextRenderer.DrawText(g, q, t.Bold, qr, t.AccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix); }
        }
        static Rectangle Fit(Size s, Rectangle r) { double k = Math.Min(1.0 * r.Width / s.Width, 1.0 * r.Height / s.Height); if (k > 1 && s.Width > 64) k = 1; int w = Math.Max(1, (int)(s.Width * k)), h = Math.Max(1, (int)(s.Height * k)); return new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h); }

        // ── 키보드 ──
        protected override bool IsInputKey(Keys k) => true;
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Took?.Invoke(); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Quick(""); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (e.Handled || e.Control || e.Alt) return;
            int step = PerRow, to = _cur;
            switch (e.KeyCode)
            {
                case Keys.Up: to -= step; break; case Keys.Down: to += step; break;
                case Keys.Left: if (PerRow == 1) return; to--; break; case Keys.Right: if (PerRow == 1) return; to++; break;
                case Keys.PageUp: to -= PageRows * step; break; case Keys.PageDown: to += PageRows * step; break;
                case Keys.Home: to = 0; break; case Keys.End: to = _v.Count - 1; break;
                case Keys.Space: if (_quick.Length > 0) return; Toggle(_cur); if (Current != null && Current.Dir && Marked.Contains(Current)) NeedSize?.Invoke(Current); e.Handled = e.SuppressKeyPress = true; return;
                case Keys.Insert: Toggle(_cur); SetCursor(_cur + 1); e.Handled = true; return;
                case Keys.Enter: if (Current != null) { Quick(""); Open?.Invoke(Current); } e.Handled = e.SuppressKeyPress = true; return;
                case Keys.Escape: if (_quick.Length > 0) Quick(""); else if (Marked.Count > 0) SetMarks(new VItem[0]); else return; e.Handled = true; return;
                case Keys.Back: if (_quick.Length > 0) { Quick(_quick.Substring(0, _quick.Length - 1)); e.Handled = e.SuppressKeyPress = true; } return;
                default: return;
            }
            to = Math.Max(0, Math.Min(_v.Count - 1, to)); e.Handled = true;
            if (e.Shift) { for (int i = Math.Min(_cur, to); i <= Math.Max(_cur, to) && i < _v.Count; i++) if (!_v[i].Up) Marked.Add(_v[i]); MarksChanged?.Invoke(); }
            _anchor = to; SetCursor(to);
        }
        public event Action<VItem> NeedSize;
        string _quick = ""; System.Windows.Forms.Timer _qt;
        /// <summary>글자를 치면 그 이름으로 바로 이동</summary>
        void Quick(string s)
        {
            _quick = s; if (_qt == null) { _qt = new System.Windows.Forms.Timer { Interval = 1600 }; _qt.Tick += (a, b) => Quick(""); }
            _qt.Stop(); Invalidate(); if (s.Length == 0) return; _qt.Start();
            int n = _v.Count; int hit = -1;
            for (int pass = 0; pass < 2 && hit < 0; pass++) for (int k = 0; k < n; k++) { int i = (_cur + k) % n; if (_v[i].Up) continue; if (pass == 0 ? _v[i].Name.StartsWith(s, StringComparison.CurrentCultureIgnoreCase) : _v[i].Name.IndexOf(s, StringComparison.CurrentCultureIgnoreCase) >= 0) { hit = i; break; } }
            if (hit >= 0) SetCursor(hit);
        }
        protected override void OnKeyPress(KeyPressEventArgs e) { base.OnKeyPress(e); if (e.Handled || char.IsControl(e.KeyChar) || (ModifierKeys & (Keys.Control | Keys.Alt)) != 0 || "+-*/".IndexOf(e.KeyChar) >= 0 && _quick.Length == 0) return; if (e.KeyChar == ' ' && _quick.Length == 0) return; Quick(_quick + e.KeyChar); e.Handled = true; }
        void Toggle(int i) { if (i < 0 || i >= _v.Count || _v[i].Up) return; if (!Marked.Remove(_v[i])) Marked.Add(_v[i]); Invalidate(); MarksChanged?.Invoke(); }

        // ── 마우스 ──
        protected override void OnMouseDown(MouseEventArgs e)
        {
            EndRename(true); Focus(); base.OnMouseDown(e);
            if (e.Button == MouseButtons.XButton1 || e.Button == MouseButtons.XButton2 || e.Button == MouseButtons.Middle) return;
            int edge = HitEdge(e.Location); if (edge >= 0 && e.Button == MouseButtons.Left) { _sizing = edge; _sizeX = e.X; _sizeW = Cols[edge].w; return; }
            if (e.Y < HeadH) { if (e.Button == MouseButtons.Left && Checks && ColRects().Any(c => c.col.Id == "name" && e.X >= c.r.X && e.X < c.r.X + CheckW)) { if (Marked.Count > 0) SetMarks(new VItem[0]); else SetMarks(_v); return; } if (e.Button == MouseButtons.Left) foreach (var (c, r, _) in ColRects()) if (r.Contains(e.X, 1)) { SortOn(c.Id); break; } if (e.Button == MouseButtons.Right) HeadMenu?.Invoke(e.Location); return; }
            _down = e.Location; int i = HitItem(e.Location);
            if (i < 0) { if (e.Button == MouseButtons.Left) { if ((ModifierKeys & Keys.Control) == 0 && Marked.Count > 0) SetMarks(new VItem[0]); _band = true; _bandBase = new HashSet<VItem>(Marked); _bandRect = Rectangle.Empty; Capture = true; } return; }
            var v = _v[i]; if (e.Button == MouseButtons.Left && OnCheck(i, e.Location)) { _anchor = i; Toggle(i); SetCursor(i); return; }
            if (e.Button == MouseButtons.Left)
            {
                if ((ModifierKeys & Keys.Shift) != 0) { if ((ModifierKeys & Keys.Control) == 0) Marked.Clear(); for (int k = Math.Min(_anchor, i); k <= Math.Max(_anchor, i) && k < _v.Count; k++) if (!_v[k].Up) Marked.Add(_v[k]); SetCursor(i); MarksChanged?.Invoke(); return; }
                if ((ModifierKeys & Keys.Control) != 0) { if (Marked.Count == 0 && Current != null && !Current.Up && _cur != i) Marked.Add(Current); _anchor = i; SetCursor(i); Toggle(i); return; }
                _drag = !v.Up; if (!Marked.Contains(v) && Marked.Count > 0) SetMarks(new VItem[0]);
                bool same = i == _cur; _anchor = i; SetCursor(i); _ = same;
            }
            else if (e.Button == MouseButtons.Right) { _rdrag = !v.Up; if (!Marked.Contains(v) && Marked.Count > 0) SetMarks(new VItem[0]); _anchor = i; SetCursor(i); }
        }
        public event Action<Point> HeadMenu;
        int _dropAt = -1; bool _rdrag, _rover; /// <summary>방금 놓은 것이 오른쪽 단추로 끈 것인지 (복사 · 이동 · 바로 가기를 물어봄)</summary>
        public static bool RightDrop;
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_sizing >= 0) { int w = Math.Max(30, _sizeW + (int)((_sizeX - e.X) * 96f / T.Dpi(96))); Cols[_sizing] = (Cols[_sizing].col, w); Invalidate(); return; }
            Cursor = HitEdge(e.Location) >= 0 ? Cursors.VSplit : Cursors.Default;
            if (_band)
            {
                _bandRect = Rectangle.FromLTRB(Math.Min(_down.X, e.X), Math.Min(_down.Y, e.Y), Math.Max(_down.X, e.X), Math.Max(_down.Y, e.Y));
                Marked.Clear(); foreach (var b in _bandBase) Marked.Add(b);
                for (int k = _heads.Count > 0 ? 0 : _top * PerRow; k < (_heads.Count > 0 ? _v.Count : Math.Min(_v.Count, (_top + PageRows + 1) * PerRow)); k++) if (!_v[k].Up && Cell(k).IntersectsWith(_bandRect)) Marked.Add(_v[k]);
                Invalidate(); MarksChanged?.Invoke(); return;
            }
            if (_rdrag && e.Button == MouseButtons.Right && (Math.Abs(e.X - _down.X) > SystemInformation.DragSize.Width * 2 || Math.Abs(e.Y - _down.Y) > SystemInformation.DragSize.Height * 2)) { _rdrag = false; var d = DragData?.Invoke(Targets()); if (d != null) { DragFrom = this; try { DoDragDrop(d, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); } finally { DragFrom = null; } } return; }
            if (_drag && e.Button == MouseButtons.Left && (Math.Abs(e.X - _down.X) > SystemInformation.DragSize.Width || Math.Abs(e.Y - _down.Y) > SystemInformation.DragSize.Height))
            {
                _drag = false; var d = DragData?.Invoke(Targets()); if (d != null) { DragFrom = this; try { DoDragDrop(d, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); } finally { DragFrom = null; } }
            }
            int h = HitItem(e.Location); if (h != _hot) { _hot = h; Invalidate(); }
        }
        public static FileGrid DragFrom;
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e); if (_sizing >= 0) { _sizing = -1; LayoutChanged?.Invoke(); return; }
            _drag = _rdrag = false; if (_band) { _band = false; Capture = false; Invalidate(); if (_bandRect.Width > 3) return; }
            if (e.Button == MouseButtons.Right && e.Y >= HeadH) Menu?.Invoke(e.Location);
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hot >= 0) { _hot = -1; Invalidate(); } }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); int i = HitItem(e.Location); if (e.Button == MouseButtons.Left && i >= 0 && !OnCheck(i, e.Location)) Open?.Invoke(_v[i]); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((ModifierKeys & Keys.Control) != 0 && View == GridView.Thumbs) { Thumb += Math.Sign(e.Delta) * 24; Bars(); Invalidate(); return; }
            int n = View == GridView.Thumbs ? 1 : 3; _top = Math.Max(0, Math.Min(Math.Max(0, RowCount - PageRows), _top - Math.Sign(e.Delta) * n)); Bars(); Invalidate();
        }

        // ── 놓기 ──
        public Func<string[], string, DragDropEffects> DropEffect;
        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e); e.Effect = DragDropEffects.None; if (!e.Data.GetDataPresent(DataFormats.FileDrop) && !e.Data.GetDataPresent("SwiftHaul.items")) return;
            int i = HitItem(PointToClient(new Point(e.X, e.Y))); int at = i >= 0 && _v[i].Dir ? i : -2; if (at != _dropAt) { _dropAt = at; Invalidate(); }
            if (DragFrom == this && at == -2) return;
            _rover = (e.KeyState & 2) != 0; bool shift = (e.KeyState & 4) != 0, ctrl = (e.KeyState & 8) != 0;
            var auto = DropEffect?.Invoke(PathsOf(e.Data), at >= 0 ? _v[at].Path : null) ?? DragDropEffects.Copy;
            e.Effect = shift && ctrl ? DragDropEffects.Link : shift ? DragDropEffects.Move : ctrl ? DragDropEffects.Copy : auto; if ((e.AllowedEffect & e.Effect) == 0) e.Effect = DragDropEffects.Copy;
        }
        protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); _dropAt = -1; Invalidate(); }
        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e); int at = _dropAt; _dropAt = -1; Invalidate(); var p = PathsOf(e.Data); if (p.Length == 0 || e.Effect == DragDropEffects.None) return;
            var ef = e.Effect; var v = at >= 0 && at < _v.Count ? _v[at] : null; bool rd = _rover; BeginInvoke(new Action(() => { RightDrop = rd; try { Dropped?.Invoke(p, v, ef); } finally { RightDrop = false; } }));
        }
        /// <summary>같은 드라이브면 이동, 다르면 복사 (탐색기와 같게)</summary>
        public static DragDropEffects Auto(IDataObject d, string to) { var p = PathsOf(d); return p.Length > 0 && Vfs.KindOf(p[0]) == Place.Local && Vfs.KindOf(to) == Place.Local && Native.SameVolume(p[0], to) ? DragDropEffects.Move : DragDropEffects.Copy; }
        internal static string[] PathsOf(IDataObject d) => d.GetDataPresent("SwiftHaul.items") && d.GetData("SwiftHaul.items") is string s ? s.Split('\n') : d.GetData(DataFormats.FileDrop) as string[] ?? new string[0];

        // ── 바로 이름 바꾸기 ──
        TextBox _ed; VItem _edItem;
        public void BeginRename()
        {
            var v = Current; if (v == null || v.Up) return; EndRename(false); EnsureVisible();
            var r = Cell(_cur); var t = T.Cur; int off = View == GridView.Thumbs ? 0 : T.Dpi(32) + CheckW;
            int nw = View == GridView.Details ? ColRects().Where(c => c.col.Id == "name").Select(c => c.r.Width).DefaultIfEmpty(r.Width).First() : r.Width;
            _edItem = v; _ed = new TextBox { Text = v.Name, BorderStyle = BorderStyle.FixedSingle, BackColor = t.Input, ForeColor = t.InputText, Font = t.Font };
            _ed.SetBounds(r.X + off, View == GridView.Thumbs ? r.Bottom - T.Fh(34) : r.Y + 1, Math.Max(T.Dpi(120), nw - off - T.Dpi(4)), r.Height);
            _ed.PreviewKeyDown += (s, e) => { if (e.KeyCode == Keys.Tab) e.IsInputKey = true; };
            _ed.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndRename(false); Focus(); }
                else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; EndRename(true); Focus(); }
                else if (e.KeyCode == Keys.Tab || e.KeyCode == Keys.Down && e.Control) { e.SuppressKeyPress = true; EndRename(true); SetCursor(_cur + (e.Shift ? -1 : 1)); BeginInvoke(new Action(BeginRename)); }
                else if (e.KeyCode == Keys.F2) { int b = _edItem.Base.Length; if (_ed.SelectionLength == b) _ed.SelectAll(); else _ed.Select(0, b); }
            };
            _ed.LostFocus += (s, e) => EndRename(true);
            Controls.Add(_ed); _ed.BringToFront(); _ed.Focus(); _ed.Select(0, v.Base.Length);
        }
        void EndRename(bool ok)
        {
            if (_ed == null) return; var ed = _ed; var v = _edItem; _ed = null; string n = ed.Text.Trim(); Controls.Remove(ed); ed.Dispose(); if (ok && n.Length > 0 && n != v.Name) Renamed?.Invoke(v, n);
        }
    }

    /// <summary>이름 거르기: 여러 개는 ; 로, * ? 와일드카드, 앞에 ! 면 빼기, /정규식/ — 별표가 없으면 '들어 있음'</summary>
    public static class Match
    {
        public static Func<string, bool> Compile(string pat, bool contains = true, bool ignoreCase = true)
        {
            pat = (pat ?? "").Trim(); if (pat.Length == 0) return s => true;
            var opt = System.Text.RegularExpressions.RegexOptions.CultureInvariant | (ignoreCase ? System.Text.RegularExpressions.RegexOptions.IgnoreCase : 0);
            if (pat.Length > 1 && pat[0] == '/' && pat.EndsWith("/")) { try { var rx = new System.Text.RegularExpressions.Regex(pat.Substring(1, pat.Length - 2), opt); return rx.IsMatch; } catch { return s => true; } }
            var inc = new List<System.Text.RegularExpressions.Regex>(); var exc = new List<System.Text.RegularExpressions.Regex>();
            foreach (var p0 in pat.Split(new[] { ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = p0.Trim(); bool no = p.StartsWith("!"); if (no) p = p.Substring(1); if (p.Length == 0) continue;
                bool wild = p.IndexOfAny(new[] { '*', '?' }) >= 0; string rx = System.Text.RegularExpressions.Regex.Escape(p).Replace(@"\*", ".*").Replace(@"\?", ".");
                if (p == "*.*") rx = ".*";
                (no ? exc : inc).Add(new System.Text.RegularExpressions.Regex(wild || !contains ? "^" + rx + "$" : rx, opt));
            }
            return s => (inc.Count == 0 || inc.Any(r => r.IsMatch(s))) && !exc.Any(r => r.IsMatch(s));
        }
    }

    /// <summary>색 규칙: 이름 무늬마다 글자색 (위에서부터 먼저 맞는 것)</summary>
    public static class Rules
    {
        public sealed class Rule { public string Pattern; public Color Light, Dark; public Func<string, bool> M; }
        static List<Rule> _r;
        public const string Default = "*.zip;*.7z;*.rar;*.tar;*.gz;*.xz;*.zst;*.cab;*.iso=#B45309,#F0A95B\n*.exe;*.msi;*.bat;*.cmd;*.ps1;*.apk=#15803D,#6FD08C\n*.jpg;*.jpeg;*.png;*.gif;*.webp;*.bmp;*.heic;*.svg=#7C3AED,#B79CF7\n*.mp4;*.mkv;*.avi;*.mov;*.webm;*.mp3;*.flac;*.wav;*.m4a;*.ogg=#BE185D,#F28CB9";
        public static string Text { get => Kit.Get("fm.colors", Default); set { Kit.Set("fm.colors", value == Default ? null : value); _r = null; _c.Clear(); } }
        public static List<Rule> All
        {
            get
            {
                if (_r != null) return _r; var r = new List<Rule>();
                foreach (var l in Text.Replace("\r", "").Split('\n')) { int i = l.LastIndexOf('='); if (i <= 0) continue; try { var c = l.Substring(i + 1).Split(','); var a = ColorTranslator.FromHtml(c[0].Trim()); r.Add(new Rule { Pattern = l.Substring(0, i).Trim(), Light = a, Dark = c.Length > 1 ? ColorTranslator.FromHtml(c[1].Trim()) : a, M = Match.Compile(l.Substring(0, i).Trim(), false) }); } catch { } }
                return _r = r;
            }
        }
        static readonly Dictionary<string, Rule> _c = new Dictionary<string, Rule>();
        public static Color? ColorOf(VItem v)
        {
            if (v.Dir || v.Up) return null; bool byExt = All.All(r => r.Pattern.Split(';').All(p => p.Trim().StartsWith("*.") && p.Trim().LastIndexOf('*') == 0)); Rule hit;
            if (byExt) { if (!_c.TryGetValue(v.Ext, out hit)) _c[v.Ext] = hit = All.FirstOrDefault(r => r.M("x." + v.Ext)); } else hit = All.FirstOrDefault(r => r.M(v.Name));
            return hit == null ? (Color?)null : T.Cur.Dark ? hit.Dark : hit.Light;
        }
    }

    // ═══════════ 아이콘 · 미리보기 그림 (뒤에서 읽어 채움) ═══════════
    public static class Icons
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SHFILEINFO { public IntPtr hIcon; public int iIcon; public uint attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfoW(string p, uint attr, ref SHFILEINFO i, int cb, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string p, IntPtr bc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IImageFactory o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IImageFactory { [PreserveSig] int GetImage(Size s, int flags, out IntPtr hbm); }
        public static event Action Ready; public static void Poke() => Ready?.Invoke();
        static readonly Dictionary<string, Image> _ic = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase), _th = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> _type = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly LinkedList<(string key, Action work)> _q = new LinkedList<(string, Action)>(); static readonly HashSet<string> _pend = new HashSet<string>(StringComparer.OrdinalIgnoreCase); static Thread[] _w;
        static readonly string[] Own = { "exe", "ico", "lnk", "url", "scr", "msc", "cur", "ani", "appref-ms" };

        public static Image Get(VItem v, bool big)
        {
            bool local = Vfs.KindOf(v.Path) == Place.Local; bool own = local && !v.Up && !Cloud.Online(v.Attr) && (Array.IndexOf(Own, v.Ext) >= 0 || v.Tag is string || (v.Dir && v.Path.Length <= 3));
            string gen = v.Dir || v.Up ? "<dir>" : "." + v.Ext, key = (big ? "L" : "S") + (own ? v.Path : gen);
            lock (_ic) if (_ic.TryGetValue(key, out var im)) return im;
            Later(key, () => { bool own_ = own && (v.Dir || !Cloud.Online(v.Path)); var i = Load(own_ ? v.Path : v.Dir || v.Up ? "folder" : "x" + gen, own_, v.Dir || v.Up, big); lock (_ic) { if (_ic.Count > 6000) _ic.Clear(); _ic[key] = i; } });
            if (!own) return null; string gk = (big ? "L" : "S") + gen; lock (_ic) return _ic.TryGetValue(gk, out var g) ? g : null;
        }
        static readonly System.Drawing.Imaging.ImageAttributes _faint = Half(); static System.Drawing.Imaging.ImageAttributes Half() { var a = new System.Drawing.Imaging.ImageAttributes(); a.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.45f }); return a; }
        /// <summary>잘라낸 것 · 숨긴 것: 흐리게</summary>
        public static void Faint(Graphics g, Image i, Rectangle r) => g.DrawImage(i, r, 0, 0, i.Width, i.Height, GraphicsUnit.Pixel, _faint);
        static readonly object _sh = new object();
        static Image Load(string p, bool real, bool dir, bool big)
        {
            try
            {
                for (int t = 0; ; t++) lock (_sh) {   // 여러 스레드에서 함께 부르면 가끔 빈 아이콘을 줌 → 한 번에 하나씩, 안 되면 다시
                var fi = new SHFILEINFO(); uint fl = 0x100u | (real ? 0u : 0x10u);   // ICON | USEFILEATTRIBUTES — 큰 그림을 줄여 그려야 배율에서도 또렷함
                if (SHGetFileInfoW(p, dir ? 0x10u : 0x80u, ref fi, Marshal.SizeOf(fi), fl) == IntPtr.Zero || fi.hIcon == IntPtr.Zero) { if (t < 3) { Thread.Sleep(30); continue; } return null; }
                using (var ic = Icon.FromHandle(fi.hIcon)) { var b = ic.ToBitmap(); DestroyIcon(fi.hIcon); return b; } }
            }
            catch { return null; }
        }
        public static string TypeName(VItem v)
        {
            if (v.Dir) return ""; if (_type.TryGetValue(v.Ext, out var s)) return s;
            var fi = new SHFILEINFO(); SHGetFileInfoW("x." + v.Ext, 0x80, ref fi, Marshal.SizeOf(fi), 0x400 | 0x10); return _type[v.Ext] = fi.type ?? "";
        }
        static readonly string[] Pics = { "jpg", "jpeg", "png", "gif", "bmp", "webp", "heic", "heif", "tif", "tiff", "mp4", "mkv", "avi", "mov", "webm", "wmv", "m4v", "pdf", "psd", "svg", "cr2", "cr3", "nef", "arw", "dng", "ico", "exe", "lnk", "ttf", "otf", "mp3", "flac", "m4a", "docx", "pptx", "xlsx", "hwp", "hwpx" };
        public static Image Thumb(VItem v, int size)
        {
            if (v.Up || v.Dir || Vfs.KindOf(v.Path) != Place.Local || Array.IndexOf(Pics, v.Ext) < 0) return null; bool away = Cloud.Online(v.Attr);
            string key = "T" + size + v.Path + v.Time.Ticks; lock (_th) if (_th.TryGetValue(key, out var im)) return im;
            Later(key, () => { Image i = ShellImage(v.Path, size, away || Cloud.Online(v.Path)); lock (_th) { if (_th.Count > 1500) _th.Clear(); _th[key] = i; } }); return null;
        }
        /// <summary>탐색기와 같은 미리보기 그림 (그림 · 영상 · 문서)</summary>
        public static Image ShellImage(string path, int size, bool? away = null)
        {
            try
            {
                bool stored = away ?? Vfs.KindOf(path) == Place.Local && Cloud.Online(path);   // 온라인에만 있으면 Windows 가 이미 갖고 있는 그림만 (내려받지 않음)
                var g = typeof(IImageFactory).GUID; if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref g, out var f) != 0) return null;
                if (f.GetImage(new Size(size, size), stored ? 0x10 | 0x8 /*INCACHEONLY | THUMBNAILONLY*/ : 0, out IntPtr h) != 0) return null;
                try { using (var b = Image.FromHbitmap(h)) { if (Image.GetPixelFormatSize(b.PixelFormat) < 32) return new Bitmap(b); var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat); try { using (var a = new Bitmap(b.Width, b.Height, d.Stride, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, d.Scan0)) { var r = new Bitmap(a); return r; } } finally { b.UnlockBits(d); } } }
                finally { DeleteObject(h); Marshal.ReleaseComObject(f); }
            }
            catch { return null; }
        }
        static void Later(string key, Action a)
        {
            lock (_q)
            {
                if (!_pend.Add(key)) return; _q.AddFirst((key, a)); while (_q.Count > 400) { _pend.Remove(_q.Last.Value.key); _q.RemoveLast(); }
                if (_w == null) { _w = new Thread[3]; for (int i = 0; i < 3; i++) { _w[i] = new Thread(Loop) { IsBackground = true, Name = "icons" + i }; _w[i].SetApartmentState(ApartmentState.STA); _w[i].Start(); } }
                Monitor.Pulse(_q);
            }
        }
        static void Loop() { while (true) { (string key, Action work) x; lock (_q) { while (_q.Count == 0) Monitor.Wait(_q); x = _q.First.Value; _q.RemoveFirst(); } try { x.work(); } catch { } lock (_q) _pend.Remove(x.key); Ready?.Invoke(); } }
    }
}

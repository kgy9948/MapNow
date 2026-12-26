// 찾은 것 목록: 수백만 줄이어도 보이는 줄만 그때 읽어 그림. 고르기는 탐색기와 같은 방식 (누르면 그것만 · Ctrl · Shift · Ctrl+A)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow.Find
{
    public sealed partial class ResultGrid : Control
    {
        public sealed class Col { public string Id, Title; public int W; public bool Right; } public static readonly Col[] Cols = { new Col { Id = "name", Title = "이름", W = 300 }, new Col { Id = "path", Title = "폴더", W = 340 }, new Col { Id = "size", Title = "크기", W = 90, Right = true }, new Col { Id = "time", Title = "수정한 날짜", W = 130 }, new Col { Id = "ext", Title = "종류", W = 120 }, new Col { Id = "created", Title = "만든 날짜", W = 130 }, new Col { Id = "attr", Title = "속성", W = 62 }, new Col { Id = "runs", Title = "연 횟수", W = 70, Right = true } };
        public List<(Col c, int w)> Shown = new List<(Col, int)>(); Index _x; Result _r = new Result(); int _cur = -1, _anchor = -1, _top, _hot = -1; public string Sort = "name"; public bool Desc, Pics; public string Empty = "";
        readonly VScrollBar _sb = new VScrollBar { Dock = DockStyle.Right, Visible = false, TabStop = false }; readonly Dictionary<int, Row> _rows = new Dictionary<int, Row>(); bool _all; readonly HashSet<int> _sel = new HashSet<int>(); long[] _fs; public bool FolderSize = true;
        sealed class Row { public VItem V; public string Folder, Short; public int ShortW; public uint Ct; public List<(int at, int len)> M; }
        public event Action<VItem, bool> Open; public event Action SelChanged, SortChanged, ColsChanged, Stale; public event Action<Point, bool> Menu; public event Action<char> Typed; public event Action Top; public Func<IDataObject> DragData; public event Action<VItem, string> Renamed;

        public ResultGrid() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); BackColor = T.Cur.Surface; Font = T.Cur.Font; TabStop = true; Controls.Add(_sb); _sb.ValueChanged += (s, e) => { if (_top != _sb.Value) { _top = _sb.Value; EndEdit(true); Invalidate(); } }; _sb.HandleCreated += (s, e) => { if (T.Cur.Dark) SetWindowTheme(_sb.Handle, "DarkMode_Explorer", null); }; Icons.Ready += OnIcons; AccessibleRole = AccessibleRole.List; Load_(); }
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string a, string b); int _iq; void OnIcons() { if (!IsHandleCreated || System.Threading.Interlocked.Exchange(ref _iq, 1) == 1) return; try { BeginInvoke(new Action(() => { _iq = 0; Invalidate(); })); } catch { _iq = 0; } }
        protected override void Dispose(bool d) { if (d) Icons.Ready -= OnIcons; base.Dispose(d); }
        void Load_() { Shown = Kit.Get("find.cols", "name:300,path:340,size:90,time:130").Split(',').Select(x => x.Split(':')).Select(p => (Cols.FirstOrDefault(c => c.Id == p[0]), int.TryParse(p.ElementAtOrDefault(1), out var w) ? Math.Max(30, w) : 100)).Where(p => p.Item1 != null).ToList(); if (Shown.Count == 0 || Shown[0].c.Id != "name") Shown.Insert(0, (Cols[0], 300)); }
        void Save_() { if (!DevShot.On) Kit.Set("find.cols", string.Join(",", Shown.Select(c => c.c.Id + ":" + c.w))); ColsChanged?.Invoke(); } public void Toggle(string id) { int i = Shown.FindIndex(c => c.c.Id == id); if (i > 0) Shown.RemoveAt(i); else if (i < 0) { var c = Cols.First(x => x.Id == id); Shown.Add((c, c.W)); } Save_(); Invalidate(); } public void ResetCols() { Kit.Set("find.cols", null); Load_(); Invalidate(); }

        // ── 내용 ──
        public Result Now => _r; public Index X => _x; public int Count => _r.Ids.Length; public int CursorRow => _cur;
        /// <summary>새 결과. keep = 색인이 바뀌어 다시 찾은 것 (보던 자리 · 고른 것 그대로)</summary>
        public void Set(Index x, Result r, bool keep)
        {
            EndEdit(false); keep = keep && _x == x && _r.Epoch == r.Epoch && !(_top == 0 && _cur <= 0 && SelCount <= 1); Fresh_(r, keep); int cid = keep && _cur >= 0 && _cur < _r.Ids.Length ? _r.Ids[_cur] : -1, tid = keep && _top * Per < _r.Ids.Length && _r.Ids.Length > 0 ? _r.Ids[_top * Per] : -1; _x = x; _r = r; _rows.Clear(); _fs = null; if (!keep) { _sel.Clear(); _all = false; _cur = _anchor = r.Ids.Length > 0 ? 0 : -1; _top = 0; if (_cur == 0) _sel.Add(r.Ids[0]); }
            else { int near = Math.Max(0, _cur); _cur = cid < 0 ? -1 : At(cid, near); if (_cur < 0 && r.Ids.Length > 0 && near > 0) _cur = Math.Min(near, r.Ids.Length - 1); if (_cur < 0 && r.Ids.Length > 0) { _cur = 0; if (_sel.Count == 0) _sel.Add(r.Ids[0]); } if (_top > 0 && tid >= 0) { int t = At(tid, _top * Per); if (t >= 0) _top = t / Per; } if (!_all && _sel.Count > 0 && _sel.Count < 5000) { var live = new HashSet<int>(); foreach (var e in _sel) if (!x.IsDead(e)) live.Add(e); _sel.Clear(); foreach (var e in live) _sel.Add(e); } _anchor = _cur; }
            Bars(); Invalidate(); SelChanged?.Invoke();
        }
        int At(int id, int near) { var a = _r.Ids; for (int d = 0; d < 4000; d++) { if (near + d < a.Length && a[near + d] == id) return near + d; if (near - d >= 0 && near - d < a.Length && a[near - d] == id) return near - d; } return Array.IndexOf(a, id); }
        Row Get(int i)
        {
            int e = _r.Ids[i]; if (_rows.TryGetValue(e, out var r)) return r; if (_rows.Count > 3000) _rows.Clear(); var x = _x; if (!x.Lock.TryEnterReadLock(200)) return null; try { if (x.Epoch != _r.Epoch || e >= x.Count) { Stale?.Invoke(); return null; } string n = x.Name(e), f = x.Folder(e); bool d = x.IsDir(e); var v = new VItem { Name = n, Path = x.FullPath(e), Dir = d, Attr = x.Attr(e), Size = d ? FolderSize && _fs != null && e < _fs.Length ? _fs[e] : -1 : x.Size(e), Time = Index.Time(x.Written(e)), Created = Index.Time(x.Created(e)), Extra = f }; if (x.IsDead(e)) v.Tag = "gone"; r = new Row { V = v, Folder = f, M = _r.Q?.Marks(n) }; _rows[e] = r; return r; } finally { x.Lock.ExitReadLock(); }
        }
        public void SetFolderSizes(long[] s) { _fs = s; _rows.Clear(); Invalidate(); } public void Forget() { _rows.Clear(); Invalidate(); }
        public VItem Current => _cur >= 0 && _cur < Count ? Get(_cur)?.V : null; public int SelCount => _all ? Count - _sel.Count : _sel.Count; bool Sel(int e) => _sel.Contains(e) != _all; public bool Chosen(int row) => Sel(_r.Ids[row]);
        public IEnumerable<int> SelIds() => _all ? _r.Ids.Where(e => !_sel.Contains(e)) : _r.Ids.Length > 200000 && _sel.Count < 100 ? _sel : _r.Ids.Where(_sel.Contains);
        /// <summary>고른 것들 (많으면 max 까지)</summary>
        public List<VItem> Items(int max = int.MaxValue) { var l = new List<VItem>(); if (_x == null) return l; _x.Lock.EnterReadLock(); try { if (_x.Epoch != _r.Epoch) return l; foreach (var e in SelIds()) { if (_x.IsDead(e)) continue; bool d = _x.IsDir(e); l.Add(new VItem { Name = _x.Name(e), Path = _x.FullPath(e), Dir = d, Attr = _x.Attr(e), Size = d ? -1 : _x.Size(e), Time = Index.Time(_x.Written(e)), Created = Index.Time(_x.Created(e)) }); if (l.Count >= max) break; } } finally { _x.Lock.ExitReadLock(); } return l; }
        public long SelSize() { long n = 0; if (_x == null || SelCount > 2000000) return 0; _x.Lock.EnterReadLock(); try { if (_x.Epoch == _r.Epoch) foreach (var e in SelIds()) if (!_x.IsDir(e)) n += _x.Size(e); } finally { _x.Lock.ExitReadLock(); } return n; }
        public void All() { _all = true; _sel.Clear(); Invalidate(); SelChanged?.Invoke(); } public void Invert() { _all = !_all; Invalidate(); SelChanged?.Invoke(); }
        void One(int i) { _all = false; _sel.Clear(); if (i >= 0 && i < Count) _sel.Add(_r.Ids[i]); } void Range(int a, int b, bool add) { if (!add) { _all = false; _sel.Clear(); } for (int i = Math.Max(0, Math.Min(a, b)); i <= Math.Max(a, b) && i < Count; i++) if (_all) _sel.Remove(_r.Ids[i]); else _sel.Add(_r.Ids[i]); } void Flip(int i) { int e = _r.Ids[i]; if (!_sel.Remove(e)) _sel.Add(e); }

        // ── 자리 ──
        int Head => Pics ? 0 : T.Fh(28); int Th => T.Dpi(FileGrid.Thumb); int RowH => Pics ? Th + T.Fh(44) : Lined ? T.Fh(31) : T.Fh(27); int AreaW => Math.Max(1, ClientSize.Width - (_sb.Visible ? _sb.Width : 0)); int Per => Pics ? Math.Max(1, AreaW / (Th + T.Dpi(26))) : 1; int Page => Math.Max(1, (ClientSize.Height - Head) / RowH); int Lines => (int)(((long)Count + Per - 1) / Per);
        void Bars() { bool need = Lines > Page; if (_sb.Visible != need) _sb.Visible = need; int max = Math.Max(0, Lines - Page); if (_top > max) _top = max; if (need) { _sb.Maximum = Lines - 1; _sb.LargeChange = Page; _sb.SmallChange = 1; if (_sb.Value != _top) _sb.Value = Math.Min(_top, Math.Max(0, _sb.Maximum - _sb.LargeChange + 1)); } } protected override void OnResize(EventArgs e) { base.OnResize(e); Bars(); }
        void Show(int i) { int l = i / Per; if (l < _top) _top = Math.Max(0, l); else if (l >= _top + Page) _top = l - Page + 1; Bars(); } Rectangle Cell(int i) { int w = AreaW / Per; return new Rectangle(i % Per * w, Head + (i / Per - _top) * RowH, Pics ? w : AreaW, RowH); }
        int Hit(Point p) { if (p.Y < Head || p.X >= AreaW) return -1; int i = ((p.Y - Head) / RowH + _top) * Per + Math.Min(Per - 1, p.X / Math.Max(1, AreaW / Per)); return i < Count ? i : -1; } public void ViewChanged() { Bars(); if (_cur >= 0) Show(_cur); Invalidate(); }
        public void Go(int i, bool extend = false) { if (Count == 0) return; i = Math.Max(0, Math.Min(Count - 1, i)); _cur = i; if (extend) Range(_anchor < 0 ? i : _anchor, i, false); else { _anchor = i; One(i); } Show(i); Invalidate(); SelChanged?.Invoke(); }
        IEnumerable<(Col c, Rectangle r, int i)> Heads() { int fix = Shown.Where(c => c.c.Id != "name" && c.c.Id != "path").Sum(c => T.Dpi(c.w)), rest = Math.Max(T.Dpi(160), AreaW - fix); bool path = Shown.Any(c => c.c.Id == "path"); int nw = T.Dpi(Shown[0].w), pw = path ? T.Dpi(Shown.First(c => c.c.Id == "path").w) : 0; if (Lined && path) { pw = Math.Max(T.Dpi(70), Math.Min(pw, (int)(AreaW * 0.37) - fix)); nw = Math.Max(1, rest - pw); } double k = (double)rest / Math.Max(1, nw + pw); int x = 0; for (int i = 0; i < Shown.Count; i++) { int w = Shown[i].c.Id == "name" ? (path ? (int)(nw * k) : rest) : Shown[i].c.Id == "path" ? rest - (int)(nw * k) : T.Dpi(Shown[i].w); yield return (Shown[i].c, new Rectangle(x, 0, w, Head), i); x += w; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(t.Surface); if (Lined) Begin_(); const TextFormatFlags F = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter; if (Count == 0) TextRenderer.DrawText(g, Empty, t.Font, new Rectangle(T.Dpi(30), Head, AreaW - T.Dpi(60), Height - Head), t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            bool wait = false; var hs = Pics ? null : Heads().ToList(); int last = Math.Min(Count, (_top + Page + 1) * Per); for (int i = _top * Per; i < last; i++)
            {
                var row = Get(i); var r = Cell(i); bool s = Sel(_r.Ids[i]); var bg = t.Surface; if (!Pics && i % 2 == 1) bg = Kit.Mix(bg, t.Surface2, 0.45); if (s) bg = Kit.Mix(t.Surface, t.Accent, Focused ? t.Dark ? 0.34 : 0.2 : t.Dark ? 0.2 : 0.11); else if (i == _hot) bg = Kit.Mix(bg, t.Text, 0.045); using (var b = new SolidBrush(bg)) g.FillRectangle(b, r); if (row == null) { wait = true; continue; } var v = row.V; bool gone = v.Tag as string == "gone"; var fg = gone ? t.SubText : Rules.ColorOf(v) ?? (v.Hidden ? t.SubText : t.Text);
                if (Pics) { var ir = new Rectangle(r.X + (r.Width - Th) / 2, r.Y + T.Dpi(5), Th, Th); var im = Icons.Thumb(v, Th); if (im != null) { double k = Math.Min(1.0 * Th / im.Width, 1.0 * Th / im.Height); if (k > 1 && im.Width > 64) k = 1; int w = Math.Max(1, (int)(im.Width * k)), h = Math.Max(1, (int)(im.Height * k)); g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(im, ir.X + (Th - w) / 2, ir.Y + (Th - h) / 2, w, h); } else { var ic = Icons.Get(v, true); if (ic != null) { int z = Math.Min(Th, T.Dpi(48)); g.DrawImage(ic, ir.X + (Th - z) / 2, ir.Y + (Th - z) / 2, z, z); } } TextRenderer.DrawText(g, v.Name, t.Font, new Rectangle(r.X + T.Dpi(6), ir.Bottom + T.Dpi(3), r.Width - T.Dpi(12), T.Fh(36)), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl); }
                else foreach (var (c, hr, _) in hs)
                    {
                        var cell = new Rectangle(hr.X + T.Dpi(8), r.Y, hr.Width - T.Dpi(12), r.Height); if (hr.Right < e.ClipRectangle.Left || hr.X > e.ClipRectangle.Right) continue; if (Lined && c.Id == "name") { Line_(g, i, v, cell, fg, gone, bg); continue; } string tx; switch (c.Id)
                        {
                            case "name": { int z = T.Dpi(18); var ic = Icons.Get(v, false); if (ic != null) g.DrawImage(ic, cell.X, cell.Y + (cell.Height - z) / 2, z, z); Name_(g, v.Name, row.M, new Rectangle(cell.X + z + T.Dpi(7), cell.Y, cell.Width - z - T.Dpi(7), cell.Height), fg, t, gone); continue; }
                            case "path": if (row.ShortW != cell.Width) { row.ShortW = cell.Width; row.Short = Align.Path(row.Folder, cell.Width - T.Dpi(3), BandKit.Ruler(t.Font)); }   // Windows 의 경로 줄이기는 한 줄에 2.5ms 나 걸림
                                TextRenderer.DrawText(g, row.Short, t.Font, new Rectangle(cell.X + T.Dpi(3), cell.Y, cell.Width - T.Dpi(3), cell.Height), t.SubText, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter); continue; case "size": tx = v.Size >= 0 ? Kit.Size(v.Size) : ""; break; case "time": tx = GCol.D(v.Time); break; case "created": tx = GCol.D(v.Created); break; case "attr": tx = GCol.AttrText(v.Attr); break; case "runs": { int n = RunLog.Count(v.Path); tx = n > 0 ? n.ToString() : ""; break; } default: tx = v.Dir ? I18n.T("폴더") : Icons.TypeName(v); break;
                        }
                        TextRenderer.DrawText(g, tx, t.Font, cell, s ? t.Text : t.SubText, F | (c.Right ? TextFormatFlags.Right : 0));
                    }
                if (s) using (var b = new SolidBrush(t.Accent)) g.FillRectangle(b, r.X, r.Y, T.Dpi(3), r.Height); if (i == _cur && Focused && SelCount != 1) using (var p = new Pen(t.Accent)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            }
            if (wait) { var tm = new Timer { Interval = 120 }; tm.Tick += (s, x) => { tm.Dispose(); if (!IsDisposed) Invalidate(); }; tm.Start(); }   // 색인을 고치는 중이라 못 읽은 줄은 곧 다시
            if (!Pics) { using (var b = new SolidBrush(t.Surface2)) g.FillRectangle(b, 0, 0, Width, Head); foreach (var (c, hr, _) in hs) { bool on = c.Id == Sort; TextRenderer.DrawText(g, I18n.T(c.Title) + (on ? Desc ? "  ▾" : "  ▴" : ""), t.Small, new Rectangle(hr.X + T.Dpi(8), 0, hr.Width - T.Dpi(12), Head), on ? t.Accent : t.SubText, F | (c.Right ? TextFormatFlags.Right : 0)); if (hr.X > 0) using (var p = new Pen(t.Border)) g.DrawLine(p, hr.X, T.Dpi(6), hr.X, Head - T.Dpi(6)); } using (var p = new Pen(t.Border)) g.DrawLine(p, 0, Head - 1, Width, Head - 1); } if (Lined) Band_(g, t);
        }
        /// <summary>이름: 맞은 글자 뒤를 옅게 칠함</summary>
        static void Name_(Graphics g, string n, List<(int at, int len)> m, Rectangle r, Color fg, Theme t, bool gone)
        {
            const TextFormatFlags F = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding; var font = t.Font; if (m != null && m.Count > 0 && m.Count < 40) using (var b = new SolidBrush(Kit.Mix(t.Surface, t.Accent, t.Dark ? 0.42 : 0.26))) foreach (var (at, len) in m) { int a = at == 0 ? 0 : TextRenderer.MeasureText(g, n.Substring(0, at), font, Size.Empty, F & ~TextFormatFlags.EndEllipsis).Width, w = TextRenderer.MeasureText(g, n.Substring(0, at + len), font, Size.Empty, F & ~TextFormatFlags.EndEllipsis).Width - a; if (a >= r.Width) continue; g.FillRectangle(b, r.X + a, r.Y + (r.Height - T.Fh(18)) / 2, Math.Min(w, r.Width - a), T.Fh(18)); }
            using (var f = gone ? new Font(font, FontStyle.Strikeout) : null) TextRenderer.DrawText(g, n, f ?? font, r, fg, F);
        }

        // ── 키보드 · 마우스 ──
        protected override bool IsInputKey(Keys k) => (k & Keys.KeyCode) != Keys.Tab; protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); } protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (e.Handled) return; int to = _cur; switch (e.KeyCode) { case Keys.Up: if (_cur < Per && !e.Shift) { Top?.Invoke(); e.Handled = true; return; } to -= Per; break; case Keys.Down: to += Per; break; case Keys.Left: if (!Pics) return; to--; break; case Keys.Right: if (!Pics) return; to++; break; case Keys.PageUp: to -= Page * Per; break; case Keys.PageDown: to += Page * Per; break; case Keys.Home: to = 0; break; case Keys.End: to = Count - 1; break; case Keys.Space: if (e.Control && _cur >= 0) { Flip(_cur); Invalidate(); SelChanged?.Invoke(); e.Handled = e.SuppressKeyPress = true; } return; case Keys.Enter: if (Current != null && !e.Alt) Open?.Invoke(Current, e.Control); e.Handled = e.SuppressKeyPress = true; return; default: return; }
            e.Handled = true; to = Math.Max(0, Math.Min(Count - 1, to)); if (e.Control && !e.Shift) { _cur = to; Show(to); Invalidate(); return; } Go(to, e.Shift);
        }
        protected override void OnKeyPress(KeyPressEventArgs e) { base.OnKeyPress(e); if (!e.Handled && !char.IsControl(e.KeyChar) && (ModifierKeys & (Keys.Control | Keys.Alt)) == 0) { Typed?.Invoke(e.KeyChar); e.Handled = true; } }
        int _size = -1, _sx, _sw; Point _down; bool _drag, _late; int Edge(Point p) { if (p.Y >= Head) return -1; foreach (var (c, r, i) in Heads()) if (i > 0 && Math.Abs(p.X - r.Left) <= T.Dpi(4)) return i; return -1; }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            EndEdit(true); Focus(); base.OnMouseDown(e); if (e.Button == MouseButtons.XButton1 || e.Button == MouseButtons.XButton2) return; int g = Edge(e.Location); if (g >= 0 && e.Button == MouseButtons.Left) { _size = g; _sx = e.X; _sw = Shown[g].w; return; }
            if (e.Y < Head) { if (e.Button == MouseButtons.Left) foreach (var (c, r, _) in Heads()) if (r.Contains(e.X, 1)) { if (Sort == c.Id) Desc = !Desc; else { Sort = c.Id; Desc = c.Id == "size" || c.Id == "time" || c.Id == "created" || c.Id == "runs"; } SortChanged?.Invoke(); break; } if (e.Button == MouseButtons.Right) Menu?.Invoke(e.Location, true); return; }
            int i = Hit(e.Location); _down = e.Location; if (i < 0) { if ((ModifierKeys & Keys.Control) == 0) { One(-1); Invalidate(); SelChanged?.Invoke(); } return; } bool on = Sel(_r.Ids[i]); if (e.Button == MouseButtons.Left) { if ((ModifierKeys & Keys.Shift) != 0) { _cur = i; Range(_anchor < 0 ? i : _anchor, i, (ModifierKeys & Keys.Control) != 0); } else if ((ModifierKeys & Keys.Control) != 0) { Flip(i); _cur = _anchor = i; } else { _drag = true; _late = on && SelCount > 1; _cur = _anchor = i; if (!_late) One(i); } } else if (!on) { One(i); _cur = _anchor = i; } else _cur = i; Invalidate(); SelChanged?.Invoke();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (_size >= 0) { bool flex = Shown[_size].c.Id == "path"; int w = Math.Max(40, _sw + (int)((_sx - e.X) * 96f / T.Dpi(96))); if (flex) { var n = Shown[0]; int d = Shown[_size].w - w; if (n.w + d >= 80) Shown[0] = (n.c, n.w + d); else w = Shown[_size].w; } Shown[_size] = (Shown[_size].c, w); if (flex) { _sx = e.X; _sw = w; } Invalidate(); return; }
            Cursor = Edge(e.Location) >= 0 ? Cursors.VSplit : Cursors.Default; if (_drag && e.Button == MouseButtons.Left && (Math.Abs(e.X - _down.X) > SystemInformation.DragSize.Width || Math.Abs(e.Y - _down.Y) > SystemInformation.DragSize.Height)) { _drag = _late = false; var d = DragData?.Invoke(); if (d != null) DoDragDrop(d, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); return; } int h = Hit(e.Location); if (h != _hot) { _hot = h; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (_size >= 0) { _size = -1; Save_(); return; } _drag = false; if (_late && e.Button == MouseButtons.Left) { _late = false; One(_cur); Invalidate(); SelChanged?.Invoke(); } if (e.Button == MouseButtons.Right && e.Y >= Head) Menu?.Invoke(e.Location, false); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hot >= 0) { _hot = -1; Invalidate(); } } protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); int i = Hit(e.Location); if (i < 0 || e.Button != MouseButtons.Left || Get(i) == null) return; bool path = false; if (!Pics) foreach (var (c, r, _) in Heads()) if (c.Id == "path" && r.Contains(e.X, 1)) path = true; Open?.Invoke(Get(i).V, path); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if ((ModifierKeys & Keys.Control) != 0) { if (Pics) FileGrid.Thumb += Math.Sign(e.Delta) * 24; ViewChanged(); return; } EndEdit(true); _top = Math.Max(0, Math.Min(Math.Max(0, Lines - Page), _top - Math.Sign(e.Delta) * (Pics ? 1 : 3))); Bars(); Invalidate(); }

        // ── 이름 바꾸기 칸 ──
        TextBox _ed; VItem _edv; public void Edit()
        {
            var v = Current; if (v == null || v.Tag as string == "gone") return; EndEdit(false); Show(_cur); var t = T.Cur; var r = Cell(_cur); int off = Pics ? 0 : T.Dpi(32), w = Pics ? r.Width : Heads().First().r.Width - off; _edv = v; _ed = new TextBox { Text = v.Name, BorderStyle = BorderStyle.FixedSingle, BackColor = t.Input, ForeColor = t.InputText, Font = t.Font }; _ed.SetBounds(r.X + off, Pics ? r.Bottom - T.Fh(34) : r.Y + 1, Math.Max(T.Dpi(120), w), r.Height);
            _ed.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndEdit(false); Focus(); } else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; EndEdit(true); Focus(); } }; _ed.LostFocus += (s, e) => EndEdit(true); Controls.Add(_ed); _ed.BringToFront(); _ed.Focus(); _ed.Select(0, v.Base.Length);
        }
        public bool Editing => _ed != null; void EndEdit(bool ok) { if (_ed == null) return; var ed = _ed; _ed = null; var n = ed.Text.Trim(); Controls.Remove(ed); ed.Dispose(); if (ok && n.Length > 0 && n != _edv.Name) Renamed?.Invoke(_edv, n); }
    }
}

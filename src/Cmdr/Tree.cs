// '한 창' 배치의 왼쪽 폴더 나무: 즐겨찾기 · 내 폴더 · 드라이브 · 휴지통. 펼칠 때만 읽고, 지금 폴더까지 저절로 펼침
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
    public sealed class FolderTree : Control
    {
        sealed class Node { public string Text, Loc, Kind; public int Level; public bool Open, Loading, Leaf, Head; public List<Node> Kids; public Node Up; public VItem V; }
        readonly Fm _fm; readonly List<Node> _roots = new List<Node>(); List<Node> _vis = new List<Node>(); int _off, _hot = -1, _drop = -1, _cur = -1; readonly VScrollBar _sb = new VScrollBar { Dock = DockStyle.Right, Visible = false, TabStop = false }; string _sig; readonly System.Windows.Forms.Timer _t = new System.Windows.Forms.Timer { Interval = 4000 }, _hold = new System.Windows.Forms.Timer { Interval = 800 }; static readonly HashSet<string> Opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string a, string b);
        public FolderTree(Fm fm)
        {
            _fm = fm; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); Dock = DockStyle.Left; Width = T.Dpi((int)Kit.GetNum("fm.treew", 230)); AllowDrop = true; TabStop = true; Controls.Add(_sb); _sb.ValueChanged += (s, e) => { _off = _sb.Value; Invalidate(); }; _sb.HandleCreated += (s, e) => { if (T.Cur.Dark) SetWindowTheme(_sb.Handle, "DarkMode_Explorer", null); }; AccessibleRole = AccessibleRole.Outline; AccessibleName = I18n.T("폴더 나무"); Icons.Ready += Ready;
            void Pins_() { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(Reload)); } catch (InvalidOperationException) { } } HandleCreated += (s, e) => WinLists.Refresh(Pins_); int tick = 0; _t.Tick += (s, e) => { if (Sig() != _sig) Reload(); if (++tick % 15 == 0) WinLists.Refresh(Pins_); }; _t.Start(); _hold.Tick += (s, e) => { _hold.Stop(); if (_drop >= 0 && _drop < _vis.Count && !_vis[_drop].Open) Expand(_vis[_drop], true); }; Ops.Touched += Touched; Disposed += (s, e) => { _t.Dispose(); _hold.Dispose(); Icons.Ready -= Ready; Ops.Touched -= Touched; }; Reload();
        }
        void Ready() { try { if (IsHandleCreated) BeginInvoke(new Action(Invalidate)); } catch { } } static string Sig() { try { return string.Join("|", DriveInfo.GetDrives().Select(d => d.Name + d.DriveType)) + "|" + Kit.Get("fm.favs", ""); } catch { return ""; } }
        void Touched(IEnumerable<string> l) { var s = new HashSet<string>(l.Select(x => x.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase); try { if (IsHandleCreated) BeginInvoke(new Action(() => { foreach (var n in All(_roots).Where(n => n.Kids != null && s.Contains(n.Loc.TrimEnd('\\'))).ToList()) Load(n); })); } catch { } }
        static IEnumerable<Node> All(IEnumerable<Node> l) { foreach (var n in l) { yield return n; if (n.Kids != null) foreach (var k in All(n.Kids)) yield return k; } }

        public void Reload()
        {
            _sig = Sig(); _roots.Clear(); Node N(string text, string loc, string kind, bool leaf = false) { var n = new Node { Text = text, Loc = loc, Kind = kind, Leaf = leaf, V = new VItem { Name = text, Path = loc, Dir = true, Tag = kind } }; _roots.Add(n); return n; } void H(string t) => _roots.Add(new Node { Text = t, Head = true, Leaf = true, Loc = "" });
            var fav = Favs.All.Select(Favs.Parse).ToList(); if (fav.Count > 0) { H("즐겨찾기"); foreach (var f in fav) N(f.name, f.loc, "fav", Vfs.KindOf(f.loc) != Place.Local); } var pins = WinLists.Pins.Where(p => !fav.Any(f => Same(f.loc, p.path))).ToList(); if (pins.Count > 0) { H("빠른 실행 (탐색기)"); foreach (var p in pins) N(p.name, p.path, "pin"); } H("내 폴더"); foreach (var (n, p) in Vfs.KnownFolders()) N(n, p, "folder"); var libs = WinLists.Libs(); if (libs.Count > 0 && WinLists.On) { H("라이브러리"); foreach (var b in libs) N(WinLists.LibName(b), "lib:" + b, "lib", true); } H("내 PC"); foreach (var v in Vfs.List("pc:", default(System.Threading.CancellationToken)).Where(v => (string)v.Tag == "drive")) N(v.Name, v.Path, "drive"); H("더 보기"); N(I18n.T("최근 파일"), "recent:", "recent", true); N(I18n.T("휴지통"), "bin:", "bin", true); N(I18n.T("내 PC") + " · " + I18n.T("서버 · 휴대폰 · 모음"), "pc:", "pc", true);
            foreach (var n in _roots.Where(n => Opened.Contains(n.Kind + n.Loc)).ToList()) Expand(n, true); Flat(); Follow();
        }
        void Flat() { _vis = new List<Node>(); void Go(IEnumerable<Node> l) { foreach (var n in l) { _vis.Add(n); if (n.Open && n.Kids != null) Go(n.Kids); } } Go(_roots); Bars(); Invalidate(); }
        int RowH => T.Fh(FileGrid.Roomy ? 40 : 27); int _pan; readonly TouchPan _tp = new TouchPan(); protected override void WndProc(ref Message m) { if (_tp.Take(ref m, d => { _pan += d; int n = _pan / RowH; if (n == 0) return; _pan -= n * RowH; _off = Math.Max(0, Math.Min(Math.Max(0, _vis.Count - Page), _off - n)); Bars(); Invalidate(); }, () => _pan = 0)) return; base.WndProc(ref m); } int Page => Math.Max(1, Height / RowH); void Bars() { bool need = _vis.Count > Page; if (_sb.Visible != need) _sb.Visible = need; int max = Math.Max(0, _vis.Count - Page); if (_off > max) _off = max; if (need) { _sb.Maximum = _vis.Count - 1; _sb.LargeChange = Page; if (_sb.Value != _off) _sb.Value = _off; } } protected override void OnResize(EventArgs e) { base.OnResize(e); Bars(); }
        void Expand(Node n, bool open, Action then = null) { if (n.Leaf) return; n.Open = open; if (open) Opened.Add(n.Kind + n.Loc); else Opened.Remove(n.Kind + n.Loc); if (open && n.Kids == null) Load(n, then); else { Flat(); then?.Invoke(); } }
        void Load(Node n, Action then = null)
        {
            if (n.Loading) return; n.Loading = true; bool hid = _fm.ShowHidden; Task.Run(() =>
            {
                List<Node> l = null; try { l = Native.List(n.Loc).Where(d => (d.Attr & Native.A_DIR) != 0 && (hid || (d.Attr & Native.A_HIDDEN) == 0) && ((d.Attr & Native.A_SYSTEM) == 0 || (d.Attr & Native.A_HIDDEN) == 0)).OrderBy(d => d.Name, NameOrder.I).Select(d => new Node { Text = d.Name, Loc = Vfs.Join(n.Loc, d.Name), Kind = "dir", Level = n.Level + 1, Up = n, V = Vfs.From(n.Loc, d) }).ToList(); } catch { l = new List<Node>(); }
                try { BeginInvoke(new Action(() => { n.Loading = false; if (n.Kids != null) { var old = n.Kids.ToDictionary(k => k.Text, StringComparer.OrdinalIgnoreCase); for (int i = 0; i < l.Count; i++) if (old.TryGetValue(l[i].Text, out var o)) l[i] = o; } n.Kids = l; if (l.Count == 0) n.Leaf = true; Flat(); then?.Invoke(); })); } catch { n.Loading = false; }
            });
        }
        string _want; /// <summary>목록이 있는 폴더까지 펼치고 표시</summary>
        public void Follow()
        {
            var loc = _fm.Act?.Loc; if (loc == null) return; _want = loc; _cur = -1; if (Vfs.KindOf(loc) != Place.Local) { _cur = _vis.FindIndex(n => !n.Head && Same(n.Loc, loc)); Invalidate(); return; }
            var root = _roots.Where(n => !n.Head && Vfs.KindOf(n.Loc) == Place.Local && Inside(loc, n.Loc)).OrderByDescending(n => n.Loc.TrimEnd('\\').Length).FirstOrDefault(); if (root != null) Down(root, loc);
        }
        void Down(Node n, string loc) { if (_want != loc) return; if (Same(n.Loc, loc)) { int i = _vis.IndexOf(n); _cur = i; if (i >= 0) { if (i < _off) _off = i; else if (i >= _off + Page) _off = i - Page / 2; Bars(); } Invalidate(); return; } Expand(n, true, () => { var k = n.Kids?.FirstOrDefault(x => Inside(loc, x.Loc)); if (k != null) Down(k, loc); else { _cur = _vis.IndexOf(n); Invalidate(); } }); }
        static bool Same(string a, string b) => string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); static bool Inside(string p, string dir) => (p.TrimEnd('\\') + "\\").StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(t.Sidebar); Theme.HQ(g); const TextFormatFlags F = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine; int w = Width - (_sb.Visible ? _sb.Width : 0);
            for (int i = _off; i < Math.Min(_vis.Count, _off + Page + 1); i++)
            {
                var n = _vis[i]; int y = (i - _off) * RowH; if (n.Head) { TextRenderer.DrawText(g, I18n.T(n.Text), t.Small, new Rectangle(T.Dpi(10), y + T.Dpi(2), w - T.Dpi(14), RowH), t.SubText, F); continue; } var r = new Rectangle(T.Dpi(4), y, w - T.Dpi(8), RowH - 1); if (i == _cur || i == _hot || i == _drop) using (var p = Theme.RoundRect(r, T.Dpi(6))) using (var b = new SolidBrush(i == _drop ? Kit.Mix(t.Sidebar, t.Accent, 0.35) : i == _cur ? t.SidebarSel : t.Hover)) g.FillPath(b, p); if (Focused && i == _cur) using (var p = Theme.RoundRect(r, T.Dpi(6))) using (var pen = new Pen(t.Accent)) g.DrawPath(pen, p);
                int x = r.X + T.Dpi(4) + n.Level * T.Dpi(14); if (!n.Leaf) using (var f = new Font("Segoe MDL2 Assets", T.Pt(6.5f))) TextRenderer.DrawText(g, n.Open ? "\uE70D" : "\uE76C", f, new Rectangle(x, y, T.Dpi(16), RowH), t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); x += T.Dpi(17); int z = T.Dpi(17); Image ic = null; if (n.Loc != "bin:" && n.Loc != "pc:" && Vfs.KindOf(n.Loc) == Place.Local) ic = Icons.Get(n.V, false); if (ic != null) g.DrawImage(ic, x, y + (RowH - z) / 2, z, z); else using (var f = new Font("Segoe MDL2 Assets", T.Pt(9.5f))) TextRenderer.DrawText(g, n.Loc == "bin:" ? "\uE74D" : n.Loc == "recent:" ? "\uE81C" : n.Kind == "lib" ? "\uE8F1" : n.Loc == "pc:" ? "\uE977" : "\uE8B7", f, new Rectangle(x, y, z, RowH), t.SidebarText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, n.Text, t.Font, new Rectangle(x + z + T.Dpi(3), y, r.Right - x - z - T.Dpi(4), RowH), i == _cur ? t.SidebarSelText : t.SidebarText, F);
            }
            using (var p = new Pen(t.Border)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
        }
        int Hit(Point p) { int i = p.Y / RowH + _off; return p.Y >= 0 && i < _vis.Count && !_vis[i].Head ? i : -1; } bool OnArrow(int i, int x) { int a = T.Dpi(8) + _vis[i].Level * T.Dpi(14); return !_vis[i].Leaf && x >= a - T.Dpi(4) && x < a + T.Dpi(18); }
        bool _sizing; protected override void OnMouseMove(MouseEventArgs e) { if (_sizing) { Width = Math.Max(T.Dpi(130), Math.Min(T.Dpi(520), e.X)); return; } bool edge = e.X >= Width - T.Dpi(4) && !_sb.Visible || _sb.Visible && e.X >= Width - _sb.Width - T.Dpi(3); int h = Hit(e.Location); Cursor = edge ? Cursors.VSplit : Cursors.Default; if (h != _hot) { _hot = h; Invalidate(); } } protected override void OnMouseLeave(EventArgs e) { _hot = -1; Invalidate(); } protected override void OnMouseWheel(MouseEventArgs e) { _off = Math.Max(0, Math.Min(Math.Max(0, _vis.Count - Page), _off - Math.Sign(e.Delta) * 3)); Bars(); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { if (_sizing) { _sizing = false; Capture = false; Kit.Set("fm.treew", Width * 96.0 / T.Dpi(96)); } }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Cursor == Cursors.VSplit && e.Button == MouseButtons.Left) { _sizing = true; Capture = true; return; } int i = Hit(e.Location); if (i < 0) return; var n = _vis[i]; if (e.Button == MouseButtons.Left && OnArrow(i, e.X)) { Expand(n, !n.Open); return; } if (e.Button == MouseButtons.Middle) { _fm.Act.NewTab(n.Loc, false); return; } if (e.Button == MouseButtons.Left) { _cur = i; _fm.Act.Go(n.Loc); _fm.Act.Grid.Focus(); return; }
            if (e.Button == MouseButtons.Right) { var m = _fm.NewMenu(); void A(string tx, Action a) => m.Items.Add(I18n.T(tx), null, (s, x) => _fm.Safe(a)); A("열기", () => _fm.Act.Go(n.Loc)); A("새 탭에서 열기", () => _fm.Act.NewTab(n.Loc)); if (!n.Leaf) A(n.Open ? "접기" : "펼치기", () => Expand(n, !n.Open)); if (Vfs.KindOf(n.Loc) == Place.Local) { m.Items.Add(new ToolStripSeparator()); A(Favs.Has(n.Loc) ? "즐겨찾기에서 빼기" : "즐겨찾기에 넣기", () => { Favs.Toggle(n.Loc); Reload(); _fm.Rail.Reload(); }); A("여기서 PowerShell 열기", () => Fm.Start("powershell.exe", "-NoLogo", n.Loc)); A("Windows 메뉴…", () => ShellX.Menu(this, new List<string> { n.Loc }, MousePosition)); A("속성", () => ShellX.Properties(new[] { n.Loc }, FindForm().Handle)); } m.Show(this, e.Location); }
        }
        protected override bool IsInputKey(Keys k) => k == Keys.Up || k == Keys.Down || k == Keys.Left || k == Keys.Right || k == Keys.Enter || base.IsInputKey(k); protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if (_cur < 0) _cur = _vis.FindIndex(n => !n.Head); Invalidate(); } protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (e.Handled || _cur < 0 || _cur >= _vis.Count) return; var n = _vis[_cur]; int d = e.KeyCode == Keys.Down ? 1 : e.KeyCode == Keys.Up ? -1 : 0; if (d != 0) { int i = _cur + d; while (i >= 0 && i < _vis.Count && _vis[i].Head) i += d; if (i >= 0 && i < _vis.Count) { _cur = i; if (i < _off) _off = i; else if (i >= _off + Page) _off = i - Page + 1; Bars(); Invalidate(); } } else if (e.KeyCode == Keys.Right) { if (!n.Open) Expand(n, true); } else if (e.KeyCode == Keys.Left) { if (n.Open) Expand(n, false); else if (n.Up != null) { _cur = _vis.IndexOf(n.Up); Invalidate(); } } else if (e.KeyCode == Keys.Enter) { _fm.Act.Go(n.Loc); _fm.Act.Grid.Focus(); } else return; e.Handled = e.SuppressKeyPress = true;
        }
        protected override void OnDragOver(DragEventArgs e) { int i = Hit(PointToClient(new Point(e.X, e.Y))); if (i >= 0 && (_vis[i].Loc == "pc:" || !e.Data.GetDataPresent(DataFormats.FileDrop) && !e.Data.GetDataPresent("SwiftHaul.items"))) i = -1; if (i != _drop) { _drop = i; _hold.Stop(); _hold.Start(); Invalidate(); } e.Effect = i < 0 ? DragDropEffects.None : (e.KeyState & 8) != 0 ? DragDropEffects.Copy : (e.KeyState & 4) != 0 || _vis[i].Loc == "bin:" ? DragDropEffects.Move : FileGrid.Auto(e.Data, _vis[i].Loc); } protected override void OnDragLeave(EventArgs e) { _drop = -1; _hold.Stop(); Invalidate(); }
        protected override void OnDragDrop(DragEventArgs e) { int i = _drop; _drop = -1; _hold.Stop(); Invalidate(); if (i < 0) return; var p = FileGrid.PathsOf(e.Data); var ef = e.Effect; var loc = _vis[i].Loc; BeginInvoke(new Action(() => _fm.Drop(_fm.Act, p, loc, ef))); }
    }
}

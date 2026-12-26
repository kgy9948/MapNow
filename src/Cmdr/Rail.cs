// 왼쪽 '장소': 드라이브(용량 막대) · 폴더 · 즐겨찾기 · 모음 · 서버 · 휴대폰 + 맨 아래 앱 화면 (작업 · 새 작업 · 설정)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    public sealed class Rail : Control
    {
        sealed class Row { public string Text, Sub, Loc, Kind; public double Bar = -1; public bool Head; public int Y, H; }
        readonly Fm _fm; List<Row> _rows = new List<Row>(); int _off, _hot = -1, _drop = -1, _total; readonly List<(string key, string icon, string text, Rectangle r)> _nav = new List<(string, string, string, Rectangle)>(); int _navHot = -1; readonly System.Windows.Forms.Timer _t = new System.Windows.Forms.Timer { Interval = 5000 }; string _sig;
        static readonly HashSet<string> Shut = new HashSet<string>((Kit.Get("fm.rail.shut", "") ?? "").Split('|'));
        public Rail(Fm fm)
        {
            _fm = fm; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); Width = T.Dpi(196); Dock = DockStyle.Left; AllowDrop = true; Reload();
            void Pins_() { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(Reload)); } catch (InvalidOperationException) { } } HandleCreated += (s, e) => WinLists.Refresh(Pins_); int tick = 0; _t.Tick += (s, e) => { var g = Sig(); if (g != _sig) Reload(); if (++tick % 12 == 0) WinLists.Refresh(Pins_); }; _t.Start(); Disposed += (s, e) => _t.Dispose();
        }
        static string Sig() { try { return string.Join("|", System.IO.DriveInfo.GetDrives().Select(d => d.Name + d.DriveType)) + Vfs.DriveRev; } catch { return ""; } }
        public void Reload()
        {
            _sig = Sig(); var l = new List<Row>(); var home = Vfs.List("pc:", default(System.Threading.CancellationToken));
            void Sec(string title, string kind, IEnumerable<Row> rows) { var r = rows.ToList(); if (r.Count == 0 && kind != "server" && kind != "set") return; l.Add(new Row { Text = title, Head = true, Kind = kind }); if (!Shut.Contains(kind)) l.AddRange(r); }
            Sec("드라이브", "drive", home.Where(v => (string)v.Tag == "drive").Select(v => new Row { Text = v.Name, Sub = v.Extra, Loc = v.Path, Kind = "drive", Bar = v.Bar }));
            Sec("즐겨찾기", "fav", Favs.All.Select(Favs.Parse).Select(f => new Row { Text = f.name, Loc = f.loc, Kind = "fav" })); Sec("빠른 실행 (탐색기)", "pin", WinLists.Pins.Where(p => !Favs.All.Select(Favs.Parse).Any(f => Same(f.loc, p.path))).Select(p => new Row { Text = p.name, Loc = p.path, Kind = "pin" })); Sec("내 폴더", "folder", home.Where(v => (string)v.Tag == "folder").Select(v => new Row { Text = v.Name, Loc = v.Path, Kind = "folder" }));
            Sec("모음", "set", Sets.Names().Select(n => new Row { Text = n, Sub = Sets.Count(n).ToString(), Loc = "set:" + n, Kind = "set" })); Sec("서버", "server", ClientNow.Sites.All.Select(s => new Row { Text = s.Name, Sub = Net.Live(s.Name) ? "●" : "", Loc = "net:" + s.Name + "|" + s.Path, Kind = "server" })); Sec("휴대폰", "phone", Vfs.DeviceCache.Select(d => new Row { Text = d.name, Loc = d.loc, Kind = "phone" }));
            _rows = l; Invalidate();
        }
        int NavH => T.Fh(34); int BodyH => Height - NavH * 3 - T.Dpi(12);
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(t.Sidebar); Theme.HQ(g); const TextFormatFlags F = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine; int y = T.Dpi(6) - _off; g.SetClip(new Rectangle(0, 0, Width, BodyH));
            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i]; r.Y = y; r.H = r.Head ? T.Fh(26) : r.Bar >= 0 ? T.Fh(38) : T.Fh(27); y += r.H; if (r.Y > BodyH || r.Y + r.H < 0) continue; var rc = new Rectangle(T.Dpi(6), r.Y, Width - T.Dpi(12), r.H);
                if (r.Head) { TextRenderer.DrawText(g, (Shut.Contains(r.Kind) ? "▸ " : "▾ ") + I18n.T(r.Text), t.Small, rc, t.SubText, F); if (r.Kind == "server" || r.Kind == "set" || r.Kind == "fav") TextRenderer.DrawText(g, "+", t.Bold, new Rectangle(rc.Right - T.Dpi(22), rc.Y, T.Dpi(20), rc.Height), t.SubText, F | TextFormatFlags.HorizontalCenter); continue; }
                bool sel = _fm.Act != null && Same(_fm.Act.Loc, r.Loc); if (sel || i == _hot || i == _drop) using (var p = Theme.RoundRect(rc, T.Dpi(6))) using (var b = new SolidBrush(i == _drop ? Kit.Mix(t.Sidebar, t.Accent, 0.35) : sel ? t.SidebarSel : t.Hover)) g.FillPath(b, p);
                int th = r.Bar >= 0 ? T.Fh(22) : r.H; TextRenderer.DrawText(g, r.Text, t.Font, new Rectangle(rc.X + T.Dpi(10), rc.Y, rc.Width - T.Dpi(14) - (string.IsNullOrEmpty(r.Sub) || r.Bar >= 0 ? 0 : T.Dpi(24)), th), sel ? t.SidebarSelText : t.SidebarText, F); if (r.Bar < 0 && !string.IsNullOrEmpty(r.Sub)) TextRenderer.DrawText(g, r.Sub, t.Small, new Rectangle(rc.Right - T.Dpi(40), rc.Y, T.Dpi(34), rc.Height), r.Sub == "●" ? t.Good : t.SubText, F | TextFormatFlags.Right);
                if (r.Bar >= 0) { var br = new Rectangle(rc.X + T.Dpi(11), rc.Y + T.Fh(25), rc.Width - T.Dpi(22), T.Dpi(4)); using (var b = new SolidBrush(t.Border)) g.FillRectangle(b, br); br.Width = (int)(br.Width * r.Bar); using (var b = new SolidBrush(r.Bar > 0.92 ? t.Danger : t.Accent)) g.FillRectangle(b, br); }
            }
            _total = y + _off; g.ResetClip(); int ny = Height - NavH * 3 - T.Dpi(4); using (var p = new Pen(t.Border)) { g.DrawLine(p, T.Dpi(10), ny - T.Dpi(4), Width - T.Dpi(10), ny - T.Dpi(4)); g.DrawLine(p, Width - 1, 0, Width - 1, Height); }
            _nav.Clear(); int run = Jobs.Active.Count(); foreach (var (k, ic, tx) in new[] { ("jobs", "\uE8AB", I18n.T("작업") + (run > 0 ? "  ● " + run : "")), ("new", "\uE710", I18n.T("새 작업")), ("settings", "\uE713", I18n.T("설정")) })
            {
                var r = new Rectangle(T.Dpi(6), ny, Width - T.Dpi(12), NavH - T.Dpi(2)); if (_navHot == _nav.Count) using (var p = Theme.RoundRect(r, T.Dpi(6))) using (var b = new SolidBrush(t.Hover)) g.FillPath(b, p); _nav.Add((k, ic, tx, r));
                using (var f = new Font("Segoe MDL2 Assets", T.Pt(t.FontSize + 1f))) TextRenderer.DrawText(g, ic, f, new Rectangle(r.X + T.Dpi(8), r.Y, T.Dpi(24), r.Height), t.SidebarText, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); TextRenderer.DrawText(g, tx, t.Font, new Rectangle(r.X + T.Dpi(36), r.Y, r.Width - T.Dpi(40), r.Height), t.SidebarText, F); ny += NavH;
            }
        }
        static bool Same(string a, string b) => string.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        int Hit(Point p) => p.Y >= BodyH ? -1 : _rows.FindIndex(r => p.Y >= r.Y && p.Y < r.Y + r.H);
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location), n = _nav.FindIndex(x => x.r.Contains(e.Location)); if (h != _hot || n != _navHot) { _hot = h; _navHot = n; Cursor = h >= 0 || n >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { _hot = _navHot = -1; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { _off = Math.Max(0, Math.Min(Math.Max(0, _total - BodyH), _off - Math.Sign(e.Delta) * T.Dpi(60))); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int n = _nav.FindIndex(x => x.r.Contains(e.Location)); if (n >= 0) { _fm.Host.ShowPage(_nav[n].key); return; } int i = Hit(e.Location); if (i < 0) return; var r = _rows[i];
            if (r.Head)
            {
                if (e.X > Width - T.Dpi(34) && r.Kind == "server") { _fm.Run("net.add"); return; } if (e.X > Width - T.Dpi(34) && r.Kind == "set") { _fm.Run("set.add"); return; } if (e.X > Width - T.Dpi(34) && r.Kind == "fav") { _fm.Run("nav.fav"); return; }
                if (!Shut.Remove(r.Kind)) Shut.Add(r.Kind); Kit.Set("fm.rail.shut", string.Join("|", Shut.Where(x => x.Length > 0))); Reload(); return;
            }
            if (e.Button == MouseButtons.Middle) { _fm.Act.NewTab(r.Loc); return; } if (e.Button == MouseButtons.Left) { if ((ModifierKeys & Keys.Control) != 0) _fm.Act.Other.Go(r.Loc); else { _fm.Act.Go(r.Loc); _fm.Act.Grid.Focus(); } return; }
            var m = _fm.NewMenu(); void A(string tx, Action a) => m.Items.Add(I18n.T(tx), null, (s, x) => _fm.Safe(a)); A("새 탭에서 열기", () => _fm.Act.NewTab(r.Loc)); A("반대쪽 창에서 열기", () => _fm.Act.Other.Go(r.Loc));
            if (r.Kind == "fav") { m.Items.Add(new ToolStripSeparator()); A("이름 바꾸기…", () => { var nn = Dialogs.Input(FindForm(), I18n.T("즐겨찾기 이름"), r.Text); if (!string.IsNullOrWhiteSpace(nn)) { Favs.All = Favs.All.Select(f => Favs.Parse(f).loc == r.Loc ? nn.Trim() + "\t" + r.Loc : f).ToList(); Reload(); } }); A("위로", () => Shift(r.Loc, -1)); A("아래로", () => Shift(r.Loc, 1)); A("즐겨찾기에서 빼기", () => { Favs.Toggle(r.Loc); Reload(); _fm.Act.Paint_(); }); }
            if (r.Kind == "server") { m.Items.Add(new ToolStripSeparator()); A("고치기…", () => { if (NetDlg.Edit(FindForm(), ClientNow.Sites.Find(r.Text))) Reload(); }); A("연결 끊기", () => { Net.Close(r.Text); Reload(); }); A("서버 지우기", () => { if (Dialogs.Confirm(FindForm(), I18n.F("'{0}' 을(를) 서버 목록에서 지울까요?", r.Text), "지우기", "취소", true)) { Net.Close(r.Text); ClientNow.Sites.All.RemoveAll(s => s.Name == r.Text); ClientNow.Sites.Save(); Reload(); } }); }
            if (r.Kind == "set") { m.Items.Add(new ToolStripSeparator()); A("모음 지우기 (파일은 그대로)", () => { Sets.Drop(r.Text); Reload(); }); }
            if (r.Kind == "drive") { m.Items.Add(new ToolStripSeparator()); A("안전하게 꺼내기", () => { var wk = DriveX.Working(r.Loc); if (wk != null) throw new System.IO.IOException(I18n.F("작업이 이 드라이브를 쓰고 있습니다: {0}", wk)); System.Threading.Tasks.Task.Run(() => { bool ok = Device.Eject(r.Loc); OpLog.Add(r.Loc + " — " + I18n.T(ok ? "USB · SD 카드를 안전하게 꺼냈습니다." : "꺼내지 못했습니다 — 다른 프로그램이 쓰고 있을 수 있습니다."), !ok); }); }); A("디스크 정리…", () => Kit.Run("cmd.exe", "/c start cleanmgr /d " + r.Loc.Substring(0, 1), 3000)); A("속성", () => ShellX.Properties(new[] { r.Loc }, FindForm().Handle)); }
            m.Show(this, e.Location);
        }
        void Shift(string loc, int d) { var l = Favs.All; int i = l.FindIndex(f => Favs.Parse(f).loc == loc), j = i + d; if (j < 0 || j >= l.Count) return; var x = l[i]; l[i] = l[j]; l[j] = x; Favs.All = l; Reload(); }
        protected override void OnDragOver(DragEventArgs e) { int i = Hit(PointToClient(new Point(e.X, e.Y))); if (i >= 0 && (_rows[i].Head || !e.Data.GetDataPresent(DataFormats.FileDrop) && !e.Data.GetDataPresent("SwiftHaul.items"))) i = -1; if (i != _drop) { _drop = i; Invalidate(); } e.Effect = i < 0 ? DragDropEffects.None : (e.KeyState & 4) != 0 ? DragDropEffects.Move : DragDropEffects.Copy; }
        protected override void OnDragLeave(EventArgs e) { _drop = -1; Invalidate(); }
        protected override void OnDragDrop(DragEventArgs e) { int i = _drop; _drop = -1; Invalidate(); if (i < 0) return; var p = e.Data.GetDataPresent("SwiftHaul.items") && e.Data.GetData("SwiftHaul.items") is string s ? s.Split('\n') : (string[])e.Data.GetData(DataFormats.FileDrop); var ef = e.Effect; var loc = _rows[i].Loc; BeginInvoke(new Action(() => _fm.Drop(_fm.Act, p, loc, ef))); }
    }
}

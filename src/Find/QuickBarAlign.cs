// 찾기 막대의 모양 B "글자 맞춤": 맞은 글자가 모든 줄에서 친 글 바로 아래 한 줄로 섬. 뒤집힌 색의 띠가 친 글에서 목록 끝까지 이어짐
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow.Find
{
    public sealed partial class QuickBar
    {
        Query _q; string Hint => Info ? I18n.T("Enter 열기 · Ctrl+Enter 폴더 · ↑ ↓ 다른 것 · Tab · Esc 돌아가기") : B ? I18n.T("Enter 열기 · Ctrl+Enter 폴더 · Tab 자세히 · Ctrl+Tab 큰 창에서 · Esc 닫기") : I18n.T("Enter 열기 · Ctrl+Enter 폴더 · Tab 큰 창에서 · Esc 닫기");
        /// <summary>자세히 보기 (모양 B): 띠가 목록 전체로 열림</summary>
        bool _info; bool Info { get => _info; set { if (_info == value || value && !B) return; _info = value; _foot.Text = Hint; (_list as AlignList)?.Open(value); Fit(); } }
        void Read(string q) { if (!B) return; try { _q = Query.Parse(_box.Text, new QOpt()); } catch (QueryError) { _q = null; } var w = _q?.Word ?? (-1, 0); if (_calc != null || Calc.Try(q) != null) w = (-1, 0); _field.Word(w.Item1, w.Item2, Motion.Ok && _open); }
        /// <summary>이름에서 맞은 자리. old = 전의 결과라 새 말이 없을 수 있음 → 새 결과가 올 때까지 그 자리 그대로</summary>
        void Mark(Item i, bool old) { if (!B) return; var n = BandKit.Nfc(i.Title); var (a, l) = _q?.Line(n) ?? (-1, 0); if (a >= 0 || !old) { i.At = a; i.Len = l; } }
        void BigWindow() { var q = _box.Text; Dismiss(false); _h?.OpenSearchWindow(); SearchViewText(q); }
        public void ToEnd() { _box.Select(_box.TextLength, 0); }
        void MoreMenu()
        {
            var m = new ContextMenuStrip { Renderer = new TMenuRenderer() }; ToolStripMenuItem It(string tx, Action a, bool on = false, string key = null) { var i = new ToolStripMenuItem(I18n.T(tx), null, (s, e) => a()) { Checked = on, ShortcutKeyDisplayString = key }; m.Items.Add(i); return i; }
            It("모양 A: 기본", () => Looks.Pick(false), !B); It("모양 B: 글자 맞춤", () => Looks.Pick(true), B); m.Items.Add(new ToolStripSeparator()); if (B) It("자세히", () => Info = !Info, Info, "Tab").Enabled = _items.Count > 0; It("큰 창에서 찾기", BigWindow, false, B ? "Ctrl+Tab" : "Tab"); It("열 때 찾던 말 남겨 두기", () => Kit.Set("bar.keep", !Kit.GetBool("bar.keep", false)), Kit.GetBool("bar.keep", false)); m.Items.Add(new ToolStripSeparator()); It("설정…", () => { Dismiss(false); _h?.Open(null)?.ShowPage("settings"); });
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose)); m.Show(_more, new Point(_more.Width, _more.Height), ToolStripDropDownDirection.BelowLeft);
        }

        /// <summary>그림 글자 하나짜리 단추</summary>
        sealed class GlyphButton : Control
        {
            readonly string _g; bool _hot; public GlyphButton(string g, string tip) { _g = g; AccessibleName = tip; AccessibleRole = AccessibleRole.PushButton; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); SetStyle(ControlStyles.Selectable, false); Cursor = Cursors.Hand; var tt = new ToolTip(); tt.SetToolTip(this, tip); Disposed += (s, e) => tt.Dispose(); }
            protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); } protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e) { var t = T.Cur; var g = e.Graphics; g.Clear(t.Surface); Theme.HQ(g); if (_hot) using (var p = Theme.RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), T.Dpi(6))) using (var b = new SolidBrush(Kit.Mix(t.Surface, t.Text, 0.08))) g.FillPath(b, p); using (var f = new Font("Segoe MDL2 Assets", T.Pt(11))) TextRenderer.DrawText(g, _g, f, ClientRectangle, t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }
        }

        sealed class AlignList : RowList
        {
            readonly QuickBar _b; readonly Flow _f = new Flow(); readonly Clock _clock; readonly Font _font; readonly Func<string, float> _w; readonly Func<string, int, int, (float, float)> _span; public readonly BandField Field; int _axis, _wide; bool _was;
            public override int RowH => T.Fh(42); public override int MinRows => _b._info ? 5 : 0; public override bool Busy => _f.Moving(Motion.Now); int InfoW => _wide < T.Dpi(560) ? 0 : T.Dpi(190); int Pad => T.Dpi(6); int Ico => T.Dpi(24);
            public AlignList(QuickBar b)
            {
                _b = b; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); SetStyle(ControlStyles.Selectable, false); AccessibleRole = AccessibleRole.List; Icons.Ready += R; _font = new Font(T.Cur.Font.FontFamily, T.Pt(13f)); _w = BandKit.Ruler(_font); _span = BandKit.Span(_font); _f.Reach = T.Dpi(180);
                Field = new BandField(_font, t => Math.Max(0, _f.Band.Value(t))) { Top_ = T.Dpi(11) }; Field.Box.Cue = I18n.T("파일 · 프로그램 · 셈 (12*3)"); _clock = new Clock(this, Tick); Field.Wake += _clock.Start; _f.SetBand(0, T.Dpi(2), 0, false);
            }
            void R() { try { if (IsHandleCreated) BeginInvoke(new Action(() => { if (!Busy) Invalidate(); })); } catch (InvalidOperationException) { } } protected override void Dispose(bool d) { if (d) { Icons.Ready -= R; _clock.Stop(); } base.Dispose(d); }
            /// <summary>막대의 너비가 정해지면 맞춤 선을 다시 (너비의 40%)</summary>
            public void Lay(int wide) { if (wide == _wide || wide <= 0) return; _wide = wide; _axis = (int)(wide * 0.40); Field.Axis = _axis - T.Dpi(46); Build(false); }
            public override void Fresh() => Build(Motion.Ok && _b._open && _b.Visible);
            void Build(bool move)
            {
                double now = Motion.Now; float left = _axis - Pad - T.Dpi(8) - Ico - T.Dpi(10), right = _wide - Pad - T.Dpi(10) - _axis - (InfoW > 0 ? InfoW + T.Dpi(14) : 0); var seen = new HashSet<string>(); var rows = new List<(string, object, Cut)>(); foreach (var i in _b._items) { string k = i.Key; while (!seen.Add(k)) k += "'"; rows.Add((k, i, Align.Place(BandKit.Nfc(i.Title), i.At, i.Len, left, right, _w, _span))); }
                _f.Set(rows, now, move); _f.SetBand(_b._box.TextLength == 0 ? 0 : Field.WordW, T.Dpi(2), now, move); if (move) _clock.Start(); else { _f.Rest(); Field.Put(now); Invalidate(); }
            }
            public void Open(bool on) { bool mv = Motion.Ok && _b.Visible; _f.SetOpen(on, Motion.Now, mv); if (mv) _clock.Start(); else Invalidate(); }
            /// <summary>숨길 때: 움직임을 끝냄</summary>
            public void Settle() { _clock.Stop(); _f.Rest(); }
            bool Tick()
            {
                if (IsDisposed || !_b.Visible) return false; double now = Motion.Now; bool m = _f.Moving(now) | Field.Moving(now); Field.Put(now); Field.Update(); Field.Box.Update(); Invalidate(); Update(); if (!m && _was) _b.Fit(); _was = m; return m;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var t = T.Cur; var g = e.Graphics; double now = Motion.Now; g.Clear(t.Surface); Theme.HQ(g); var (fill, ink) = BandKit.Colors(t); double open = Math.Max(0, Math.Min(1, _f.Open.Value(now))); int bw = Math.Max(0, (int)Math.Round(_f.Band.Value(now))), tall = (int)Math.Round(Math.Max(0, _f.Tall.Value(now)) * RowH) + (_f.Tall.Value(now) > 0.02 ? T.Dpi(4) : 0); if (_b._box.TextLength == 0 && _f.Live.Count == 0 && _f.Past.Count == 0) tall = 0;
                var band = Rectangle.FromLTRB((int)(_axis * (1 - open)), 0, (int)(_axis + bw + (Width - _axis - bw) * open), (int)(tall + (Height - tall) * open)); if (open < 1) { if (Sel < _f.Live.Count) using (var p = Theme.RoundRect(new Rectangle(Pad, T.Dpi(4) + Sel * RowH, Width - Pad * 2, RowH), T.Dpi(7))) using (var b = new SolidBrush(Kit.Mix(t.Surface, t.Accent, (t.Dark ? 0.32 : 0.18) * (1 - open)))) g.FillPath(b, p); Rows(g, now, t, false, t.Text, t.SubText, t.Surface, 1); }
                // 두 겹째: 띠 안에서만, 바탕과 글자색을 바꿔 같은 줄을 한 번 더
                if (band.Width > 0 && band.Height > 0)
                {
                    var st = g.Save(); g.SetClip(band); foreach (var l in _f.Live.Concat(_f.Past)) { double k = l.Band.Value(now) * (l.Gone ? l.A.Value(now) : 1); if (k > 0.99 || open > 0.3) continue; int x = _axis + (int)(bw * k); g.SetClip(new Rectangle(x, Y(l, now), Math.Max(0, band.Right - x), RowH), System.Drawing.Drawing2D.CombineMode.Exclude); }
                    using (var b = new SolidBrush(fill)) g.FillRectangle(b, band); if (Sel < _f.Live.Count && open < 1) using (var b = new SolidBrush(Kit.Mix(fill, ink, 0.12 * (1 - open)))) g.FillRectangle(b, band.X, T.Dpi(4) + Sel * RowH, band.Width, RowH); double ra = Math.Max(0, 1 - open * 2.2); if (ra > 0) Rows(g, now, t, true, ink, Kit.Mix(fill, ink, 0.75), fill, ra); if (open > 0.35) Card(g, t, fill, ink, (open - 0.35) / 0.65); g.Restore(st);
                }
            }
            int Y(Lane l, double now) => T.Dpi(4) + (int)Math.Round(l.Y.Value(now) * RowH);
            void Rows(Graphics g, double now, Theme t, bool inBand, Color fg, Color sub, Color bg, double part)
            {
                int info = InfoW, rx = Width - Pad - T.Dpi(10) - info; foreach (var l in _f.Past.Concat(_f.Live))
                {
                    double a = l.A.Value(now) * part; if (a <= 0.01) continue; var it = (Item)l.Tag; int y = Y(l, now), x = _axis + (int)Math.Round(l.Left(now)); if (y > Height) continue; bool sel = !l.Gone && Sel < _f.Live.Count && _f.Live[Sel] == l; var back = sel && !inBand ? Kit.Mix(bg, t.Accent, t.Dark ? 0.32 : 0.18) : bg; var c = Kit.Mix(back, it.Kind == "calc" && !inBand ? (t.Dark ? Kit.Mix(t.Accent, Color.White, 0.25) : t.Accent) : fg, a);
                    var st = g.Save(); g.SetClip(new Rectangle(Pad, y, Math.Max(0, (info > 0 ? rx - T.Dpi(8) : Width - Pad) - Pad), RowH), System.Drawing.Drawing2D.CombineMode.Intersect); BandKit.Text(g, l.C.Text, _font, x, y, RowH, c); int z = Ico, ix = Math.Max(Pad + T.Dpi(8), x - z - T.Dpi(10)); var ir = new Rectangle(ix, y + (RowH - z) / 2, z, z);
                    if (it.Kind == "calc") using (var f = new Font("Segoe MDL2 Assets", T.Pt(13))) TextRenderer.DrawText(g, "\uE8EF", f, ir, Kit.Mix(back, inBand ? fg : t.Accent, a), BandKit.F | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); else { var im = it.Kind == "app" ? Programs.Icon(it.V.Path) : Icons.Get(it.V, true); if (im != null) BandKit.Image(g, im, ir, a); }
                    g.Restore(st); if (info <= 0) continue; var sc = Kit.Mix(back, sub, a * 0.9); const TextFormatFlags R = BandKit.F | TextFormatFlags.Right | TextFormatFlags.VerticalCenter; if (it.Kind != "file") { TextRenderer.DrawText(g, it.Kind == "calc" ? I18n.T("Enter 로 답 복사") : it.Sub, t.Small, new Rectangle(rx, y, info, RowH), sc, R | TextFormatFlags.EndEllipsis); continue; }
                    int h = T.Fh(17), y0 = y + (RowH - h * 2) / 2; TextRenderer.DrawText(g, Short(it.Sub, info), t.Small, new Rectangle(rx, y0, info, h), sc, R); TextRenderer.DrawText(g, (it.V.Dir ? I18n.T("폴더") : Kit.Size(it.V.Size)) + " · " + it.V.Time.ToString("yyyy-MM-dd"), t.Small, new Rectangle(rx, y0 + h, info, h), Kit.Mix(back, sub, a * 0.75), R);
                }
            }
            // 한 번 줄인 경로는 기억
            readonly Dictionary<string, string> _short = new Dictionary<string, string>(); string Short(string p, int room) { var k = room + "|" + p; if (_short.TryGetValue(k, out var s)) return s; if (_short.Count > 400) _short.Clear(); return _short[k] = Align.Path(p, room, BandKit.Ruler(T.Cur.Small)); }
            /// <summary>자세히: 열린 띠 위에 고른 것 하나를 크게</summary>
            void Card(Graphics g, Theme t, Color fill, Color ink, double a)
            {
                var it = _b.Sel; if (it == null) return; a = Math.Max(0, Math.Min(1, a)); var fg = Kit.Mix(fill, ink, a); var sub = Kit.Mix(fill, ink, a * 0.8); int m = T.Dpi(26), z = Math.Min(T.Dpi(200), Height - m * 2); var th0 = it.Kind == "file" ? Icons.Thumb(it.V, z) : null; int zw = th0 != null && th0.Width > 64 ? z : T.Dpi(110), x = m + zw + T.Dpi(24), w = Width - x - m, tall = Math.Min(Height - m, it.Kind == "file" ? T.Fh(23) * (it.V.Dir ? 4 : 5) + T.Fh(40) : T.Fh(60)), y = Math.Max(T.Dpi(14), (Height - tall) / 2) + (int)((1 - a) * T.Dpi(8)); var box = new Rectangle(m, (Height - z) / 2, zw, z); const TextFormatFlags L = BandKit.F | TextFormatFlags.EndEllipsis;
                if (it.Kind == "calc") using (var f = new Font("Segoe MDL2 Assets", T.Pt(44))) TextRenderer.DrawText(g, "\uE8EF", f, box, fg, BandKit.F | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                else { var th = th0; var im = th ?? (it.Kind == "app" ? Programs.Icon(it.V.Path) : Icons.Get(it.V, true)); if (im != null) { double k = Math.Min(1.0 * zw / im.Width, 1.0 * z / im.Height); if (th == null) k = Math.Min(k, Math.Max(1, T.Dpi(72) / (double)im.Width)); int iw = (int)(im.Width * k), ih = (int)(im.Height * k); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; BandKit.Image(g, im, new Rectangle(box.X + (zw - iw) / 2, box.Y + (z - ih) / 2, iw, ih), a); } }
                var name = it.Title; int hh = Math.Min(T.Fh(56), TextRenderer.MeasureText(g, name, t.Header, new Size(w, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl).Height); TextRenderer.DrawText(g, name, t.Header, new Rectangle(x, y, w, hh), fg, TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping); y += hh + T.Dpi(8);
                if (it.Kind != "file") { TextRenderer.DrawText(g, it.Sub, t.Font, new Rectangle(x, y, w, T.Fh(22)), sub, L); return; } var v = it.V; void Line(string k, string s, bool path = false) { if (y + T.Fh(22) > Height) return; TextRenderer.DrawText(g, I18n.T(k), t.Small, new Rectangle(x, y, T.Dpi(86), T.Fh(22)), sub, L | TextFormatFlags.VerticalCenter); TextRenderer.DrawText(g, s, t.Font, new Rectangle(x + T.Dpi(90), y, w - T.Dpi(90), T.Fh(22)), fg, BandKit.F | TextFormatFlags.VerticalCenter | (path ? TextFormatFlags.PathEllipsis : TextFormatFlags.EndEllipsis)); y += T.Fh(23); }
                Line("폴더", v.Extra, true); Line("종류", v.Dir ? I18n.T("폴더") : Icons.TypeName(v)); if (!v.Dir) Line("크기", Kit.Size(v.Size) + " (" + v.Size.ToString("N0") + ")"); Line("수정한 날짜", v.Time.ToString("yyyy-MM-dd HH:mm")); if (v.Created.Year > 1970) Line("만든 날짜", v.Created.ToString("yyyy-MM-dd HH:mm"));
            }

            int Hit(Point p) { if (_b._info) return -1; int i = (p.Y - T.Dpi(4)) / RowH; return p.Y >= T.Dpi(4) && i < _b._items.Count ? i : -1; } Point _last;
            protected override void OnMouseMove(MouseEventArgs e) { if (e.Location == _last) return; _last = e.Location; int i = Hit(e.Location); if (i >= 0 && i != Sel) { Sel = i; Invalidate(); } }
            protected override void OnMouseUp(MouseEventArgs e) { if (_b._info) { if (e.Button == MouseButtons.Left) _b.Info = false; return; } int i = Hit(e.Location); if (i < 0) return; Sel = i; Invalidate(); if (e.Button == MouseButtons.Left) _b.Go((ModifierKeys & Keys.Control) != 0); }
        }
    }
}

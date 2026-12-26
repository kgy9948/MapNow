// 찾기 창의 모양 B "글자 맞춤": 보이는 줄의 이름만 맞은 글자를 한 줄로 세움. 친 글이 바뀔 때만 움직이고, 굴리기 · 정렬은 바로
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow.Find
{
    public sealed partial class ResultGrid
    {
        readonly bool _b = Looks.B; bool Lined => _b && !Pics; Font _lf; public Font LineFont => _lf ?? (_lf = new Font(T.Cur.Font.FontFamily, T.Pt(T.Cur.FontSize + 1.5f)));
        Dictionary<int, Lane> _lanes = new Dictionary<int, Lane>(), _next; readonly Glide _bw = new Glide(); Clock _clock; bool _fresh, _moveNow; double _typed, _widest, _t; int _geo; string _qt; readonly List<(int row, Lane l, Rectangle cell, Color bg)> _now = new List<(int, Lane, Rectangle, Color)>();
        /// <summary>맞춤 선 (목록 너비의 36%)</summary>
        public int AxisX => (int)(Width * 0.36); /// <summary>움직이는 동안 화면마다 · 글 상자도 움직이는 중인지</summary>
        public event Action<double> Frame; public Func<double, bool> AlsoMoving; public double BandW(double now) => Pics ? _typed : Math.Max(0, _bw.Value(now));
        public void Wake() { if (_clock == null) _clock = new Clock(this, Tick); _clock.Start(); }
        /// <summary>친 말의 너비가 바뀜 (결과는 조금 뒤에 옴)</summary>
        public void Said(double w) { if (!_b) return; _typed = Math.Max(T.Dpi(2), w); Aim(Motion.Ok && Visible); }
        void Aim(bool move) { double to = Math.Max(_typed, _typed > T.Dpi(2) ? _widest : 0); if (move) { if (to == _bw.To) return; _bw.Go(to, Motion.Now); Wake(); } else { _bw.Jump(to); Frame?.Invoke(Motion.Now); Invalidate(); } }
        void Fresh_(Result r, bool keep) { if (!_b) return; var q = r.Q?.Text ?? ""; if (q != _qt) { _qt = q; _fresh = true; _moveNow = Motion.Ok && Visible && !keep; } else if (!keep) _lanes.Clear(); }
        bool Tick() { if (IsDisposed || !Visible) return false; double now = Motion.Now; bool m = _bw.Moving(now) || _lanes.Values.Any(l => l.Moving(now)) || AlsoMoving?.Invoke(now) == true; Frame?.Invoke(now); if (!Pics) { Invalidate(new Rectangle(0, 0, Heads().First().r.Width, Height)); } Update(); return m; }

        void Begin_()
        {
            _t = Motion.Now; _now.Clear(); int geo = Width * 7919 + AreaW; if (geo != _geo) { _geo = geo; _lanes.Clear(); _fresh = false; } _next = new Dictionary<int, Lane>(); _widest = _fresh ? 0 : _widest;
        }
        Lane Lane_(int row, VItem v, Rectangle cell)
        {
            int id = _r.Ids[row]; if (_next.TryGetValue(id, out var l)) return l; _lanes.TryGetValue(id, out l); if (l == null || _fresh)
            {
                var n = BandKit.Nfc(v.Name); var (at, len) = _r.Q?.Line(n) ?? (-1, 0); int ax = AxisX, z = T.Dpi(18) + T.Dpi(7); var f = LineFont; var c = Align.Place(n, at, len, ax - cell.X - z, cell.Right - ax, BandKit.Ruler(f), BandKit.Span(f)); bool isNew = l == null; if (isNew) l = new Lane(); l.C = c; double d = Math.Min(row - _top, 11) * Flow.Step;
                if (_fresh && _moveNow) { if (isNew) { l.X.Jump(-Math.Max(0, c.Full - T.Dpi(140))); l.Band.Jump(c.Hit ? 1 : 0); l.A.Jump(0); } l.X.Go(-c.Full, _t, d); l.A.Go(1, _t, isNew ? d : 0); l.Band.Go(c.Hit ? 1 : 0, _t); } else { l.X.Jump(-c.Full); l.A.Jump(1); l.Band.Jump(c.Hit ? 1 : 0); }
            }
            if (l.C.Hit) _widest = Math.Max(_widest, l.C.Band); _next[id] = l; return l;
        }
        void Line_(Graphics g, int row, VItem v, Rectangle cell, Color fg, bool gone, Color bg)
        {
            var l = Lane_(row, v, cell); l.Gone = gone; _now.Add((row, l, cell, bg)); double a = l.A.Value(_t); int x = AxisX + (int)Math.Round(l.Left(_t)), z = T.Dpi(18); var st = g.Save(); g.SetClip(cell, CombineMode.Intersect); var ic = Icons.Get(v, false); if (ic != null) BandKit.Image(g, ic, new Rectangle(Math.Max(cell.X, x - z - T.Dpi(7)), cell.Y + (cell.Height - z) / 2, z, z), a); Name_(g, l, x, cell, Kit.Mix(bg, fg, a)); g.Restore(st);
        }
        void Name_(Graphics g, Lane l, int x, Rectangle cell, Color c) { if (l.Gone) using (var f = new Font(LineFont, FontStyle.Strikeout)) BandKit.Text(g, l.C.Text, f, x, cell.Y, cell.Height, c); else BandKit.Text(g, l.C.Text, LineFont, x, cell.Y, cell.Height, c); }
        /// <summary>두 겹째: 머리글부터 마지막 줄까지 띠, 그 안에서 이름을 뒤집힌 색으로 한 번 더</summary>
        void Band_(Graphics g, Theme t)
        {
            _lanes = _next; if (_fresh) { _fresh = false; if (_moveNow) { _moveNow = false; Wake(); } } double to = _typed > T.Dpi(2) ? Math.Max(_typed, _widest) : _typed; if (to != _bw.To) { if (Motion.Ok && _clock != null && _lanes.Values.Any(l => l.Moving(_t))) _bw.Go(to, _t); else { _bw.Jump(to); if (IsHandleCreated) BeginInvoke(new Action(() => Frame?.Invoke(Motion.Now))); } }
            int ax = AxisX, w = (int)Math.Round(BandW(_t)); if (w <= 0) return; var (fill, ink) = BandKit.Colors(t); int bottom = _now.Count > 0 ? _now[_now.Count - 1].cell.Bottom : Head; var band = Rectangle.FromLTRB(ax, 0, ax + w, bottom); var st = g.Save(); g.SetClip(band, CombineMode.Intersect); foreach (var (_, l, cell, _) in _now) { double k = l.Band.Value(_t); if (k > 0.99) continue; int x = ax + (int)(w * k); g.SetClip(new Rectangle(x, cell.Y, Math.Max(0, band.Right - x), cell.Height), CombineMode.Exclude); }
            using (var b = new SolidBrush(fill)) g.FillRectangle(b, band); foreach (var (row, l, cell, _) in _now) { var back = fill; if (Sel(_r.Ids[row])) { back = Kit.Mix(fill, ink, 0.14); using (var b = new SolidBrush(back)) g.FillRectangle(b, ax, cell.Y, w, cell.Height); } Name_(g, l, ax + (int)Math.Round(l.Left(_t)), cell, Kit.Mix(back, ink, l.A.Value(_t))); } g.Restore(st);
        }
    }
}

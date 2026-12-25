// 보기 · 고치기 · 미리보기 · 두 파일 비교 · 소리
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    /// <summary>어두운 테마에서 Windows 스크롤바도 어둡게</summary>
    static class DarkBars
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
        public static void On(Control c) { if (!T.Cur.Dark) return; void Do() => SetWindowTheme(c.Handle, "DarkMode_Explorer", null); if (c.IsHandleCreated) Do(); c.HandleCreated += (s, e) => Do(); }
    }

    /// <summary>글 · 16진 보기 (직접 그림, 아주 큰 파일도 조각만 읽음)</summary>
    sealed class TextPane : Control
    {
        readonly VScrollBar _v = new VScrollBar { Dock = DockStyle.Right }; readonly HScrollBar _h = new HScrollBar { Dock = DockStyle.Bottom }; string[] _l = new string[0]; List<(int line, int from, int len)> _rows = new List<(int, int, int)>(); int _top, _left, _cw = 8, _lh = 16; public bool Wrap, Hex, Numbers = true; FileStream _f; long _len; Font _font; int _selA = -1, _selB = -1; public string Needle = ""; bool _drag; public int Line => _top; public Dictionary<int, Color> Tint; public event Action Scrolled;
        public TextPane() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = true; _font = new Font("Consolas", T.Pt(T.Cur.FontSize + 0.5f)); Controls.Add(_v); Controls.Add(_h); DarkBars.On(_v); DarkBars.On(_h); _v.ValueChanged += (s, e) => { _top = _v.Value; Invalidate(); Scrolled?.Invoke(); }; _h.ValueChanged += (s, e) => { _left = _h.Value; Invalidate(); }; Disposed += (s, e) => { _f?.Dispose(); _font.Dispose(); }; BackColor = T.Cur.Surface; Cursor = Cursors.IBeam; }
        public void SetText(string s) { Close(); Hex = false; _l = s.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'); _top = _left = 0; _selA = _selB = -1; Rows(); }
        public void SetLines(string[] l) { Close(); Hex = false; _l = l; Rows(); }
        public void SetHex(string file) { Close(); _f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); _len = _f.Length; Hex = true; _top = _left = 0; _selA = _selB = -1; Rows(); }
        public void Close() { _f?.Dispose(); _f = null; } public int LineCount => Hex ? (int)Math.Min(int.MaxValue - 100, (_len + 15) / 16) : _l.Length; int RowCount => Hex || !Wrap ? LineCount : _rows.Count;
        int Gut => Hex ? 0 : Numbers ? (LineCount.ToString().Length + 2) * _cw : T.Dpi(6); int PageR => Math.Max(1, (Height - (_h.Visible ? _h.Height : 0)) / _lh);
        public void Rows()
        {
            using (var g = CreateGraphics()) { _cw = Math.Max(4, TextRenderer.MeasureText(g, new string('0', 100), _font, Size.Empty, TextFormatFlags.NoPadding).Width / 100); _lh = _font.Height + T.Dpi(2); } _rows = new List<(int, int, int)>();
            if (Wrap && !Hex) { int w = Math.Max(20, (Width - _v.Width - Gut) / _cw - 1); for (int i = 0; i < _l.Length; i++) { var s = _l[i]; int a = 0; do { int n = 0, c = 0; while (a + n < s.Length && c < w) { c += W(s[a + n]); n++; } if (n == 0 && a < s.Length) n = 1; _rows.Add((i, a, n)); a += n; } while (a < s.Length); } }
            _h.Visible = !Wrap && !Hex; int max = Wrap || Hex ? 0 : _l.Length == 0 ? 0 : Math.Min(5000, _l.Max(x => Math.Min(5000, x.Length))); _h.Maximum = Math.Max(0, max * 2); _h.LargeChange = 40; _v.Minimum = 0; _v.LargeChange = PageR; _v.Maximum = Math.Max(0, RowCount - 1); if (_top > Math.Max(0, RowCount - PageR)) _v.Value = _top = Math.Max(0, RowCount - PageR); Invalidate();
        }
        static int W(char c) => c == '\t' ? 4 : c >= 0x1100 && (c <= 0x115f || c >= 0x2e80 && c <= 0xa4cf || c >= 0xac00 && c <= 0xd7a3 || c >= 0xf900 && c <= 0xfaff || c >= 0xfe30 && c <= 0xfe6f || c >= 0xff00 && c <= 0xff60) ? 2 : 1;
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (IsHandleCreated) Rows(); } protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Rows(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(t.Surface); const TextFormatFlags F = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping; int n = PageR + 1;
            for (int r = 0; r < n && _top + r < RowCount; r++)
            {
                int y = r * _lh; if (Hex) { long off = (long)(_top + r) * 16; var b = new byte[16]; _f.Position = off; int k = 0, x; while (k < 16 && (x = _f.Read(b, k, 16 - k)) > 0) k += x; var sb = new StringBuilder(off.ToString("X8") + "  "); for (int i = 0; i < 16; i++) { sb.Append(i < k ? b[i].ToString("X2") + " " : "   "); if (i == 7) sb.Append(' '); } if (_selA >= 0 && off >= _selA * 16L && off <= _selB * 16L) using (var br = new SolidBrush(Kit.Mix(t.Surface, t.Accent, 0.3))) g.FillRectangle(br, 0, y, Width, _lh); TextRenderer.DrawText(g, sb.ToString(), _font, new Point(T.Dpi(8), y), t.Text, F); TextRenderer.DrawText(g, new string(b.Take(k).Select(c => c >= 32 && c < 127 ? (char)c : '·').ToArray()), _font, new Point(T.Dpi(8) + _cw * 61, y), t.SubText, F); continue; }
                var (li, from, len) = Wrap ? _rows[_top + r] : (_top + r, 0, _l[_top + r].Length); var s = _l[li]; if (Tint != null && Tint.TryGetValue(li, out var c0)) using (var br = new SolidBrush(c0)) g.FillRectangle(br, 0, y, Width, _lh); if (_selA >= 0 && li >= Math.Min(_selA, _selB) && li <= Math.Max(_selA, _selB)) using (var br = new SolidBrush(Kit.Mix(t.Surface, t.Accent, 0.28))) g.FillRectangle(br, Gut, y, Width, _lh);
                if (Numbers && from == 0) TextRenderer.DrawText(g, (li + 1).ToString(), _font, new Rectangle(0, y, Gut - _cw, _lh), Kit.Mix(t.Surface, t.SubText, 0.7), F | TextFormatFlags.Right); if (len > 6000) len = 6000; var part = s.Substring(from, len); if (!Wrap && _left > 0) part = part.Length > _left ? part.Substring(_left) : ""; if (part.Length > 1200) part = part.Substring(0, 1200); part = Expand(part);
                if (Needle.Length > 0) for (int p = 0; (p = part.IndexOf(Needle, p, StringComparison.OrdinalIgnoreCase)) >= 0; p += Needle.Length) using (var br = new SolidBrush(Kit.Mix(t.Surface, t.Warn, 0.5))) g.FillRectangle(br, Gut + part.Take(p).Sum(W) * _cw, y, Needle.Sum(W) * _cw, _lh);
                TextRenderer.DrawText(g, part, _font, new Point(Gut, y), t.Text, F);
            }
        }
        static string Expand(string s) => s.Replace("\t", "    ").Replace('\0', '·');
        protected override void OnMouseWheel(MouseEventArgs e) { Scroll_(-Math.Sign(e.Delta) * 3); } void Scroll_(int d) => _v.Value = Math.Max(0, Math.Min(Math.Max(0, RowCount - PageR), _top + d));
        int At(int y) { int r = Math.Max(0, Math.Min(RowCount - 1, _top + y / _lh)); return Wrap && !Hex && r < _rows.Count ? _rows[r].line : r; }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left && RowCount > 0) { int l = At(e.Y); if ((ModifierKeys & Keys.Shift) != 0 && _selA >= 0) _selB = l; else _selA = _selB = l; _drag = true; Invalidate(); } } protected override void OnMouseMove(MouseEventArgs e) { if (!_drag) return; if (e.Y < 0) Scroll_(-1); else if (e.Y > Height) Scroll_(1); _selB = At(e.Y); Invalidate(); } protected override void OnMouseUp(MouseEventArgs e) => _drag = false;
        protected override bool IsInputKey(Keys k) => (k & Keys.KeyCode) >= Keys.PageUp && (k & Keys.KeyCode) <= Keys.Down || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.Handled) return; e.Handled = true; if (e.KeyCode == Keys.Down) Scroll_(1); else if (e.KeyCode == Keys.Up) Scroll_(-1); else if (e.KeyCode == Keys.PageDown || e.KeyCode == Keys.Space) Scroll_(PageR - 1); else if (e.KeyCode == Keys.PageUp) Scroll_(1 - PageR); else if (e.KeyCode == Keys.Home) Scroll_(-int.MaxValue / 2); else if (e.KeyCode == Keys.End) Scroll_(int.MaxValue / 2); else if (e.Control && e.KeyCode == Keys.A) { _selA = 0; _selB = LineCount - 1; Invalidate(); } else if (e.Control && e.KeyCode == Keys.C) Copy(); else e.Handled = false; }
        public void Copy() { if (_selA < 0 || Hex) return; int a = Math.Min(_selA, _selB), b = Math.Max(_selA, _selB); var s = string.Join("\r\n", _l.Skip(a).Take(b - a + 1)); if (s.Length > 0) Clipboard.SetDataObject(s, true, 5, 60); }
        public void GoLine(int line, bool select = true) { if (RowCount == 0) return; line = Math.Max(0, Math.Min(LineCount - 1, line)); int row = Wrap && !Hex ? _rows.FindIndex(x => x.line == line) : line; if (select) _selA = _selB = line; _v.Value = Math.Max(0, Math.Min(Math.Max(0, RowCount - PageR), row - PageR / 3)); Invalidate(); }
        public void SetTop(int row) { row = Math.Max(0, Math.Min(Math.Max(0, RowCount - PageR), row)); if (row != _top) _v.Value = row; }
        /// <summary>다음 · 이전 찾기 (글: 줄, 16진: 글 또는 16진 바이트). 찾은 줄 또는 -1</summary>
        public int Find(string q, bool back, bool regex)
        {
            if (q.Length == 0) return -1; int start = _selA >= 0 ? _selA : back ? LineCount : -1; if (Hex) { var hx = q.Replace(" ", ""); byte[] pat = Regex.IsMatch(hx, @"^(0x)?([0-9a-fA-F]{2})+$") && (q.Contains(" ") || q.StartsWith("0x")) ? Enumerable.Range(0, (hx = hx.StartsWith("0x") ? hx.Substring(2) : hx).Length / 2).Select(i => Convert.ToByte(hx.Substring(i * 2, 2), 16)).ToArray() : Encoding.UTF8.GetBytes(q); long pos = (start + 1) * 16L; var buf = new byte[1 << 20]; while (pos < _len) { _f.Position = pos; int n = 0, r; while (n < buf.Length && (r = _f.Read(buf, n, buf.Length - n)) > 0) n += r; for (int i = 0; i + pat.Length <= n; i++) { int j = 0; while (j < pat.Length && buf[i + j] == pat[j]) j++; if (j == pat.Length) { int l = (int)((pos + i) / 16); GoLine(l); return l; } } if (n < buf.Length) break; pos += n - pat.Length + 1; } return -1; }
            Regex rx = regex ? new Regex(q, RegexOptions.IgnoreCase) : null; Needle = regex ? "" : q; for (int k = 1; k <= _l.Length; k++) { int i = ((start + (back ? -k : k)) % _l.Length + _l.Length) % _l.Length; if (rx != null ? rx.IsMatch(_l[i]) : _l[i].IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0) { GoLine(i); return i; } } return -1;
        }
        public void Zoom(int d) { float s = Math.Max(6, Math.Min(40, _font.Size + d)); _font.Dispose(); _font = new Font("Consolas", s); Rows(); }
    }

    sealed class PicPane : Control
    {
        Image _im; float _z = 0; PointF _o; Point _d; bool _drag; public int Turn; public Size Px => _im?.Size ?? Size.Empty;
        public PicPane() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); Disposed += (s, e) => _im?.Dispose(); }
        public void Set(Image im) { _im?.Dispose(); _im = im; _z = 0; _o = PointF.Empty; Turn = 0; Invalidate(); } float Fit => _im == null ? 1 : Math.Min(1f, Math.Min((float)Width / _im.Width, (float)Height / _im.Height)); public float Scale_ => _z > 0 ? _z : Fit; public void Rotate_(int deg) { if (_im == null) return; _im.RotateFlip(deg == 90 ? RotateFlipType.Rotate90FlipNone : RotateFlipType.Rotate270FlipNone); Invalidate(); } public void Actual() { _z = _z == 1f ? 0 : 1f; _o = PointF.Empty; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e) { var t = T.Cur; var g = e.Graphics; g.Clear(t.Window); if (_im == null) return; float z = Scale_, w = _im.Width * z, h = _im.Height * z; var r = new RectangleF((Width - w) / 2 + _o.X, (Height - h) / 2 + _o.Y, w, h); using (var b = new HatchBrush(HatchStyle.LargeCheckerBoard, Kit.Mix(t.Surface, t.Border, 0.5), t.Surface)) g.FillRectangle(b, r); g.InterpolationMode = z >= 2 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(_im, r); }
        protected override void OnMouseWheel(MouseEventArgs e) { float z = Scale_; _z = Math.Max(0.02f, Math.Min(32f, z * (e.Delta > 0 ? 1.25f : 0.8f))); float k = _z / z; float cx = e.X - Width / 2f, cy = e.Y - Height / 2f; _o = new PointF(cx - (cx - _o.X) * k, cy - (cy - _o.Y) * k); Invalidate(); } protected override void OnMouseDown(MouseEventArgs e) { Focus(); _drag = true; _d = e.Location; } protected override void OnMouseMove(MouseEventArgs e) { if (!_drag) return; _o = new PointF(_o.X + e.X - _d.X, _o.Y + e.Y - _d.Y); _d = e.Location; Invalidate(); } protected override void OnMouseUp(MouseEventArgs e) => _drag = false; protected override void OnMouseDoubleClick(MouseEventArgs e) => Actual();
        /// <summary>WebP · HEIC 도 (Windows 코덱), 촬영 방향대로</summary>
        public static Image Load(string p, int max = 0)
        {
            var ms = new MemoryStream(File.ReadAllBytes(p)); var b = new System.Windows.Media.Imaging.BitmapImage(); b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile; b.StreamSource = ms; if (max > 0) b.DecodePixelWidth = max; b.EndInit(); var c = new System.Windows.Media.Imaging.FormatConvertedBitmap(b, System.Windows.Media.PixelFormats.Bgra32, null, 0); var bm = new Bitmap(c.PixelWidth, c.PixelHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb); var d = bm.LockBits(new Rectangle(0, 0, bm.Width, bm.Height), System.Drawing.Imaging.ImageLockMode.WriteOnly, bm.PixelFormat); try { c.CopyPixels(System.Windows.Int32Rect.Empty, d.Scan0, d.Stride * d.Height, d.Stride); } finally { bm.UnlockBits(d); }
            switch (Pic.Orient(p)) { case 3: bm.RotateFlip(RotateFlipType.Rotate180FlipNone); break; case 6: bm.RotateFlip(RotateFlipType.Rotate90FlipNone); break; case 8: bm.RotateFlip(RotateFlipType.Rotate270FlipNone); break; case 2: bm.RotateFlip(RotateFlipType.RotateNoneFlipX); break; case 4: bm.RotateFlip(RotateFlipType.RotateNoneFlipY); break; case 5: bm.RotateFlip(RotateFlipType.Rotate90FlipX); break; case 7: bm.RotateFlip(RotateFlipType.Rotate270FlipX); break; } return bm;
        }
    }

    sealed class Viewer : ToolForm
    {
        readonly TextPane _t = new TextPane { Dock = DockStyle.Fill }; readonly PicPane _p = new PicPane { Dock = DockStyle.Fill, Visible = false }; string _file; List<string> _all; readonly TSegment _mode; readonly TCombo _enc; readonly TInput _q; readonly TCheck _wrap, _rx; bool _set; static readonly (string n, Func<Encoding> e)[] Encs = { ("자동", () => null), ("UTF-8", () => new UTF8Encoding(false)), ("한국어 (949)", () => Encoding.GetEncoding(949)), ("UTF-16 LE", () => Encoding.Unicode), ("UTF-16 BE", () => Encoding.BigEndianUnicode), ("일본어 (932)", () => Encoding.GetEncoding(932)), ("중국어 (936)", () => Encoding.GetEncoding(936)), ("서유럽 (1252)", () => Encoding.GetEncoding(1252)), ("DOS (437)", () => Encoding.GetEncoding(437)) }; const int Max = 64 << 20;
        Viewer() : base(null, "보기", 980, 700)
        {
            _mode = new TSegment("글", "16진", "그림"); _enc = new TCombo(150, Encs.Select(x => (object)I18n.T(x.n)).ToArray()); _q = new TInput(200); _wrap = new TCheck("줄 바꿈") { Checked = Kit.GetBool("fm.wrap", false) }; _rx = new TCheck("정규식"); var nx = new TButton("다음"); var pv = new TButton("이전"); Row(_mode, _enc, _wrap, Lb("찾기"), _q, _rx, nx, pv); Mid.Controls.Add(_t); Mid.Controls.Add(_p);
            _mode.SelectedIndexChanged += (s, e) => { if (!_set) Try(() => Mode(_mode.SelectedIndex)); }; _enc.SelectedIndexChanged += (s, e) => { if (!_set) Try(() => Mode(0)); }; _wrap.CheckedChanged += (s, e) => { Kit.Set("fm.wrap", _wrap.Checked); _t.Wrap = _wrap.Checked; _t.Rows(); }; nx.Click += (s, e) => Find(false); pv.Click += (s, e) => Find(true); _q.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Find(e.Shift); } };
            Btn("닫기", BtnKind.Normal, Close); Btn("고치기", BtnKind.Normal, () => { Editor.Open(Owner, _file, null); Close(); }); Btn("다음 파일", BtnKind.Normal, () => Step(1)); Btn("이전 파일", BtnKind.Normal, () => Step(-1));
            KeyDown += (s, e) => { if (_q.Box.Focused && e.KeyCode != Keys.F3) return; if (e.KeyCode == Keys.F3) Find(e.Shift); else if (e.Control && e.KeyCode == Keys.F) _q.Box.Focus(); else if (e.Control && e.KeyCode == Keys.G) { var n = Dialogs.Input(this, "몇 번째 줄로?"); if (int.TryParse(n, out var l)) _t.GoLine(l - 1); } else if (e.Control && (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add)) _t.Zoom(1); else if (e.Control && (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract)) _t.Zoom(-1); else if (_p.Visible && e.KeyCode == Keys.R) _p.Rotate_(e.Shift ? 270 : 90); else if (e.KeyCode == Keys.N || _p.Visible && e.KeyCode == Keys.Right) Step(1); else if (e.KeyCode == Keys.P || _p.Visible && e.KeyCode == Keys.Left) Step(-1); else if (e.KeyCode == Keys.F4) { Editor.Open(Owner, _file, null); Close(); } else return; e.Handled = e.SuppressKeyPress = true; };
        }
        void Find(bool back) => Try(() => { int hit = _t.Find(_q.Text, back, _rx.Checked); if (hit < 0) Info.Text = I18n.T("찾지 못했습니다"); else Info.Text = I18n.F("{0}번째 줄", hit + 1); });
        public static void Open(IWin32Window owner, string file, List<string> all, int mode = -1) { var v = new Viewer(); v._all = all; v.Load_(file, mode); v.Show(owner); v._t.Focus(); }
        void Step(int d) { if (_all == null || _all.Count < 2) return; int i = _all.FindIndex(x => string.Equals(x, _file, StringComparison.OrdinalIgnoreCase)); Load_(_all[((i + d) % _all.Count + _all.Count) % _all.Count], -1); }
        void Load_(string f, int mode) { _file = f; Text = Path.GetFileName(f) + " — " + I18n.T("보기"); if (mode < 0) { var ext = VItem.ExtOf(Path.GetFileName(f)); if (Array.IndexOf(Pic.In, ext) >= 0) mode = 2; else { var b = new byte[8000]; int n; using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) n = s.Read(b, 0, b.Length); mode = TextTool.Binary(b, n) ? 1 : 0; } } _set = true; _mode.SelectedIndex = mode; _set = false; try { Mode(mode); } catch (Exception ex) when (mode == 2) { Kit.Log("그림: " + ex.Message); _set = true; _mode.SelectedIndex = 1; _set = false; Mode(1); } }
        void Mode(int m)
        {
            long len = new FileInfo(_file).Length; _t.Visible = m != 2; _p.Visible = m == 2; _t.Wrap = _wrap.Checked; string d = Kit.Size(len); if (m == 2) { _p.Set(PicPane.Load(_file)); d += " · " + _p.Px.Width + " × " + _p.Px.Height + " · " + I18n.T("휠 = 확대 · R = 돌려 보기 · 두 번 누르기 = 실제 크기"); }
            else if (m == 1) { _t.SetHex(_file); d += " · " + I18n.T("찾기에 16진 바이트(예: 50 4B 03)도 됩니다"); } else { var enc = Encs[Math.Max(0, _enc.SelectedIndex)].e(); string tx; if (enc == null) { var doc = TextTool.Load(_file, Max); tx = doc.Text; d += " · " + doc.EncName; } else { var b = new byte[Math.Min(Max, len)]; using (var s = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { int n = 0, r; while (n < b.Length && (r = s.Read(b, n, b.Length - n)) > 0) n += r; } tx = enc.GetString(b); } _t.SetText(tx); d += " · " + I18n.F("{0}줄", _t.LineCount.ToString("N0")); if (len > Max) d += " · " + I18n.T("큰 파일이라 앞 64 MB 만"); } Info.Text = d;
        }
    }

    sealed class Editor : ToolForm
    {
        readonly RichTextBox _b; string _file; Encoding _enc; bool _crlf = true, _dirty; Action _saved; readonly TInput _q, _r; readonly TCombo _e, _n;
        Editor() : base(null, "고치기", 960, 700)
        {
            var t = T.Cur; _b = new RichTextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, AcceptsTab = true, WordWrap = Kit.GetBool("fm.edwrap", false), DetectUrls = false, BackColor = t.Surface, ForeColor = t.Text, Font = new Font("Consolas", T.Pt(t.FontSize + 1)), ScrollBars = RichTextBoxScrollBars.Both, HideSelection = false }; DarkBars.On(_b); Mid.Padding = new Padding(T.Dpi(8), T.Dpi(6), 0, 0); Mid.Controls.Add(_b); _q = new TInput(170); _r = new TInput(170); var nx = new TButton("다음"); var rp = new TButton("모두 바꾸기"); _e = new TCombo(140, "UTF-8", "UTF-8 (BOM)", "UTF-16 LE", "한국어 (949)"); _n = new TCombo(110, "CRLF", "LF"); Row(Lb("찾기"), _q, nx, Lb("바꿀 글"), _r, rp, _e, _n);
            nx.Click += (s, e) => Find(); _q.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Find(); } }; rp.Click += (s, e) => { if (_q.Text.Length == 0) return; int n = Regex.Matches(_b.Text, Regex.Escape(_q.Text), RegexOptions.IgnoreCase).Count; if (n > 0) { _b.SelectAll(); _b.SelectedText = Regex.Replace(_b.Text, Regex.Escape(_q.Text), _r.Text.Replace("$", "$$"), RegexOptions.IgnoreCase); } Info.Text = I18n.F("{0}곳을 바꿨습니다", n); };
            _b.TextChanged += (s, e) => { if (!_dirty) { _dirty = true; Title_(); } }; _b.SelectionChanged += (s, e) => { int l = _b.GetLineFromCharIndex(_b.SelectionStart); Info.Text = I18n.F("{0}번째 줄 · {1}번째 칸", l + 1, _b.SelectionStart - _b.GetFirstCharIndexOfCurrentLine() + 1); }; _e.SelectedIndexChanged += (s, e) => Dirty(); _n.SelectedIndexChanged += (s, e) => Dirty(); Btn("닫기", BtnKind.Normal, Close); Btn("저장", BtnKind.Primary, Save);
            KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.S) Try(Save); else if (e.Control && e.KeyCode == Keys.F) _q.Box.Focus(); else if (e.KeyCode == Keys.F3) Find(); else if (e.Control && e.KeyCode == Keys.V && _b.Focused) { if (Clipboard.ContainsText()) _b.SelectedText = Clipboard.GetText(); } else return; e.Handled = e.SuppressKeyPress = true; };
            FormClosing += (s, e) => { if (!_dirty || e.CloseReason != CloseReason.UserClosing && e.CloseReason != CloseReason.FormOwnerClosing) return; int c = Dialogs.Choose(this, I18n.T("고친 내용을 저장할까요?"), "저장", "저장 안 함", "취소"); if (c == 0) { try { Save(); } catch (Exception ex) { Dialogs.Error(this, ex.Message); e.Cancel = true; } } else if (c != 1) e.Cancel = true; };
        }
        void Dirty() { if (_file != null && Visible) { _dirty = true; Title_(); } } void Title_() => Text = (_dirty ? "● " : "") + Path.GetFileName(_file) + " — " + I18n.T("고치기");
        void Find() { if (_q.Text.Length == 0) return; int i = _b.Find(_q.Text, Math.Min(_b.TextLength, _b.SelectionStart + _b.SelectionLength), RichTextBoxFinds.None); if (i < 0) i = _b.Find(_q.Text, 0, RichTextBoxFinds.None); if (i < 0) Info.Text = I18n.T("찾지 못했습니다"); else { _b.Select(i, _q.Text.Length); _b.ScrollToCaret(); } }
        public static void Open(IWin32Window owner, string file, Action saved)
        {
            if (new FileInfo(file).Length > 20 << 20) throw new IOException(I18n.T("20 MB 가 넘는 파일은 보기(F3)로 여세요.")); var raw = File.ReadAllBytes(file); if (TextTool.Binary(raw, raw.Length) && !Dialogs.Confirm(owner, I18n.T("글 파일이 아닌 것 같습니다. 고쳐서 저장하면 망가질 수 있습니다. 그래도 열까요?"), "열기", "취소", true)) return; var d = TextTool.Load(file); var v = new Editor { _file = file, _enc = d.Enc, _saved = saved }; v._crlf = d.Text.Contains("\r\n") || !d.Text.Contains("\n"); v._e.SelectedIndex = d.Enc is UnicodeEncoding ? 2 : d.Enc.CodePage == 949 ? 3 : d.Bom ? 1 : 0; v._n.SelectedIndex = v._crlf ? 0 : 1; v._b.Text = d.Text; v._b.ClearUndo(); v._dirty = false; v.Title_(); v.Show(owner); v._b.Focus(); v._b.Select(0, 0);
        }
        void Save() { var enc = _e.SelectedIndex == 1 ? new UTF8Encoding(true) : _e.SelectedIndex == 2 ? Encoding.Unicode : _e.SelectedIndex == 3 ? Encoding.GetEncoding(949) : (Encoding)new UTF8Encoding(false); var s = TextTool.Eol(_b.Text, _n.SelectedIndex == 0 ? "\r\n" : "\n"); if (enc.CodePage == 949 && enc.GetString(enc.GetBytes(s)) != s && !Dialogs.Confirm(this, I18n.T("이 인코딩으로 적을 수 없는 글자가 ? 로 바뀝니다. 저장할까요?"), "저장", "취소", true)) throw new OperationCanceledException(); TextTool.Save(_file, s, enc, Kit.GetBool("fm.bak", false)); _dirty = false; Title_(); Info.Text = I18n.T("저장했습니다") + " " + DateTime.Now.ToString("HH:mm:ss"); OpLog.Add(I18n.F("저장: {0}", _file)); _saved?.Invoke(); Ops.Touch(Path.GetDirectoryName(_file)); }
    }

    /// <summary>아래 선반의 미리보기: 그림 · 글 · 압축 안 목록 · 상세 정보</summary>
    sealed class PreviewBox : Panel
    {
        readonly TextPane _t = new TextPane { Dock = DockStyle.Fill, Visible = false, Numbers = false }; readonly PicPane _p = new PicPane { Dock = DockStyle.Fill, Visible = false }; readonly TList _l = new TList { Dock = DockStyle.Fill, Visible = false, Sortable = false }; readonly Label _m; readonly TList _d = new TList { Dock = DockStyle.Right, Width = T.Dpi(320), Sortable = false }; string _cur; int _gen; readonly TButton _get = new TButton("내려받아 보기", BtnKind.Normal, "\uE896") { Visible = false }; VItem _v; bool _yes;
        public PreviewBox() { var t = T.Cur; _get.Click += (s, e) => { var v = _v; _cur = null; _yes = true; try { Show_(v); } finally { _yes = false; } }; Resize += (s, e) => Mid_(); Controls.Add(_get); _win.Click += (s, e) => { _win.Visible = false; Live(true); }; Controls.Add(_win); VisibleChanged += (s, e) => { if (!Visible) Unlive(); }; BackColor = t.Surface; _m = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = t.SubText, BackColor = t.Surface, UseMnemonic = false }; _l.Col("이름", 420).Col("크기", 100, 1).Col("수정한 날짜", 140); _d.Col("항목", 110).Col("값", 200); Controls.Add(_t); Controls.Add(_p); Controls.Add(_l); Controls.Add(_m); Controls.Add(_d); }
        /// <summary>좁고 긴 자리: 정보를 아래로</summary>
        public void Tall() { _d.Dock = DockStyle.Bottom; _d.Height = T.Dpi(190); }
        // ── Windows 미리보기 (따로 된 프로세스) ──
        readonly TButton _win = new TButton("Windows 미리보기", BtnKind.Normal, "\uE890") { Visible = false }; LivePreview _live; /// <summary>고르기만 해도 저절로 (끔이 기본)</summary>
        public static bool Auto { get => Kit.GetBool("fm.live", false); set => Kit.Set("fm.live", value); }
        void Unlive() { if (_live == null) return; var l = _live; _live = null; Controls.Remove(l); l.Dispose(); }
        /// <summary>이 파일을 맡은 처리기가 있으면 단추를, 저절로면 바로</summary>
        void Offer(VItem v) { if (v == null || LivePreview.Handler(v.Ext) == null) return; if (Auto && !LivePreview.Broken(v.Ext) && !LivePreview.FromWeb(v.Path)) { Live(false); return; } _win.Visible = true; Mid_(); }
        void Live(bool asked)
        {
            var v = _v; if (v == null) return; if (asked && LivePreview.FromWeb(v.Path) && !Dialogs.Confirm(FindForm(), I18n.F("인터넷에서 받은 파일입니다: {0}\n\n미리보기는 파일을 다른 프로그램으로 읽습니다. 믿을 수 있는 파일일 때만 보세요.", v.Name), "보기", "취소")) { Offer(v); return; }
            if (_live == null) { _live = new LivePreview { Dock = DockStyle.Fill, Visible = false }; Controls.Add(_live); _live.BringToFront(); _d.SendToBack(); _live.Shown_ += () => { if (_live != null) Only(_live); }; _live.Failed += why => { _m.Text = why; Only(_m); }; } int g = _gen; try { _live.Visible = true; _live.BringToFront(); _live.Show_(v.Path); } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException) { _m.Text = ex.Message; Only(_m); }
        }
        void Mid_() { _win.Location = new Point(T.Dpi(10), Math.Max(0, Height - (_d.Dock == DockStyle.Bottom ? _d.Height : 0) - _win.Height - T.Dpi(10))); _win.BringToFront(); int w = Width - (_d.Dock == DockStyle.Right ? _d.Width : 0), h = Height - (_d.Dock == DockStyle.Bottom ? _d.Height : 0); _get.Location = new Point(Math.Max(0, (w - _get.Width) / 2), h / 2 + T.Dpi(22)); _get.BringToFront(); }
        void Only(Control c) { _get.Visible = _win.Visible = false; if (_live != null) _live.Visible = c == _live; if (c != _live) Unlive(); _t.Visible = c == _t; _p.Visible = c == _p; _l.Visible = c == _l; _m.Visible = c == _m; }
        public void Show_(VItem v)
        {
            if (v?.Path == _cur && v != null) return; _cur = v?.Path; int g = ++_gen; if (v == null || v.Up) { _m.Text = ""; _d.SetRows(new TRow[0]); Only(_m); return; } var info = new List<TRow> { new TRow(null, I18n.T("이름"), v.Name) }; if (v.Size >= 0) info.Add(new TRow(null, I18n.T("크기"), Kit.Size(v.Size) + " (" + v.Size.ToString("N0") + ")")); if (v.Time.Year > 1902) info.Add(new TRow(null, I18n.T("수정한 날짜"), v.Time.ToString("yyyy-MM-dd HH:mm:ss"))); if (v.Created.Year > 1902) info.Add(new TRow(null, I18n.T("만든 날짜"), v.Created.ToString("yyyy-MM-dd HH:mm:ss"))); if (GCol.AttrText(v.Attr).Length > 0) info.Add(new TRow(null, I18n.T("속성"), GCol.AttrText(v.Attr))); if (!string.IsNullOrEmpty(v.Extra)) info.Add(new TRow(null, I18n.T("정보"), v.Extra)); _d.SetRows(info); if (v.Dir || Vfs.KindOf(v.Path) != Place.Local) { _m.Text = v.Dir ? v.Name : I18n.T("F3 을 누르면 가져와서 보여 줍니다"); Only(_m); return; }
            // 온라인에만 있는 파일은 고르기만 해서는 내려받지 않음
            _v = v; if (!_yes && Cloud.Online(v.Path)) { _m.Text = I18n.F("온라인에만 있는 파일입니다 ({0})", Kit.Size(v.Size)); Only(_m); _get.Visible = true; Mid_(); return; }
            Task.Run(() =>
            {
                Action show = null; bool more = false; List<(string, string)> det = null; try
                {
                    if (Pic.Is(v) && v.Size < 200 << 20) { var im = PicPane.Load(v.Path, 1600); show = () => { _p.Set(im); Only(_p); }; }
                    else if (ZipNow.Archive.OpenExts.Contains("." + v.Ext) && v.Size < 2L << 30) { var a = Vfs.OpenArc(v.Path); var rows = a.Entries.Take(1000).Select(e => new TRow(null, e.Name, e.IsDir ? "" : Kit.Size(e.USize), GCol.D(e.Time))).ToList(); show = () => { _l.SetRows(rows); Only(_l); }; }
                    else { var b = new byte[8000]; int n; using (var s = new FileStream(v.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) n = s.Read(b, 0, b.Length); if (n > 0 && !TextTool.Binary(b, n)) { var tx = TextTool.Load(v.Path, 256 << 10).Text; show = () => { _t.SetText(tx); Only(_t); }; } else { var im = Icons.ShellImage(v.Path, 256); more = true; show = im == null ? (Action)(() => { _m.Text = v.Name; Only(_m); }) : () => { _p.Set((Image)im.Clone()); Only(_p); }; } }
                    det = Media.Details(v.Path);
                }
                catch (Exception ex) { show = show ?? (() => { _m.Text = ex.Message; Only(_m); }); }
                try { BeginInvoke(new Action(() => { if (g != _gen || IsDisposed) return; show?.Invoke(); if (more) Offer(v); if (det != null) _d.SetRows(info.Concat(det.Where(x => info.All(i => i.Cells[0] != x.Item1)).Take(40).Select(x => new TRow(null, x.Item1, x.Item2)))); })); } catch { }
            });
        }
    }

    sealed class CompareForm : ToolForm
    {
        readonly TextPane _a = new TextPane { Dock = DockStyle.Fill }, _b = new TextPane { Dock = DockStyle.Fill }; readonly List<int> _diffs = new List<int>(); int _at = -1; bool _sync;
        CompareForm(string a, string b) : base(null, Path.GetFileName(a) + " ↔ " + Path.GetFileName(b), 1100, 720)
        {
            var t = T.Cur; var tl = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = t.Border }; tl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); tl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); tl.RowStyles.Add(new RowStyle(SizeType.Absolute, T.Fh(28))); tl.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); Label H(string p) => new Label { Text = p, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 1, 1), BackColor = t.Surface2, ForeColor = t.Text, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false }; tl.Controls.Add(H(a), 0, 0); tl.Controls.Add(H(b), 1, 0); _a.Margin = new Padding(0, 0, 1, 0); _b.Margin = new Padding(0); tl.Controls.Add(_a, 0, 1); tl.Controls.Add(_b, 1, 1); Mid.Controls.Add(tl);
            _a.Scrolled += () => { if (_sync) return; _sync = true; _b.SetTop(_a.Line); _sync = false; }; _b.Scrolled += () => { if (_sync) return; _sync = true; _a.SetTop(_b.Line); _sync = false; }; Btn("닫기", BtnKind.Normal, Close); var n = Btn("다음 차이", BtnKind.Primary, () => Go(1)); Btn("이전 차이", BtnKind.Normal, () => Go(-1)); KeyDown += (s, e) => { if (e.KeyCode == Keys.F8 || e.KeyCode == Keys.N) Go(1); else if (e.KeyCode == Keys.F7 || e.KeyCode == Keys.P) Go(-1); }; Info.Text = I18n.T("비교하는 중"); string msg = ""; string[] la = null, lb = null; List<(int a, int b, bool same)> r = null;
            Shown += (s, e) => Work(ct => { long d = Sum.FirstDiff(a, b, ct); long x = new FileInfo(a).Length, y = new FileInfo(b).Length; msg = d < 0 ? "✔ " + I18n.T("두 파일의 내용이 완전히 같습니다") : I18n.F("첫 차이: {0}번째 바이트 (0x{1}) · 크기 {2} / {3}", (d + 1).ToString("N0"), d.ToString("X"), Kit.Size(x), Kit.Size(y)); byte[] pa = Head(a), pb = Head(b); if (Math.Max(x, y) > 30 << 20 || TextTool.Binary(pa, pa.Length) || TextTool.Binary(pb, pb.Length)) return; la = TextTool.Eol(TextTool.Load(a).Text, "\n").Split('\n'); lb = TextTool.Eol(TextTool.Load(b).Text, "\n").Split('\n'); r = LineDiff.Run(la, lb); }, () =>
            {
                Info.Text = msg; if (r == null) { _a.SetHex(a); _b.SetHex(b); return; } _a.Numbers = _b.Numbers = false; var A = new string[r.Count]; var B = new string[r.Count]; _a.Tint = new Dictionary<int, Color>(); _b.Tint = new Dictionary<int, Color>(); int w = Math.Max(la.Length, lb.Length).ToString().Length; for (int i = 0; i < r.Count; i++) { var (x, y, same) = r[i]; A[i] = (x >= 0 ? (x + 1).ToString().PadLeft(w) : new string(' ', w)) + "  " + (x >= 0 ? la[x] : ""); B[i] = (y >= 0 ? (y + 1).ToString().PadLeft(w) : new string(' ', w)) + "  " + (y >= 0 ? lb[y] : ""); if (same) continue; if (x >= 0) _a.Tint[i] = Kit.Mix(t.Surface, y >= 0 ? t.Warn : t.Danger, 0.25); else _a.Tint[i] = t.Surface2; if (y >= 0) _b.Tint[i] = Kit.Mix(t.Surface, x >= 0 ? t.Warn : t.Good, 0.25); else _b.Tint[i] = t.Surface2; if (i == 0 || r[i - 1].same) _diffs.Add(i); } _a.SetLines(A); _b.SetLines(B); if (_diffs.Count > 0) { Info.Text = I18n.F("다른 곳 {0}군데", _diffs.Count) + " · " + msg; Go(1); }
            });
        }
        static byte[] Head(string p) { var b = new byte[8000]; int n; using (var s = File.OpenRead(p)) n = s.Read(b, 0, b.Length); Array.Resize(ref b, n); return b; }
        void Go(int d) { if (_diffs.Count == 0) return; _at = ((_at + d) % _diffs.Count + _diffs.Count) % _diffs.Count; _a.GoLine(_diffs[_at], false); _b.GoLine(_diffs[_at], false); }
        public static void Open(IWin32Window o, string a, string b) => new CompareForm(a, b).Show(o);
    }

    /// <summary>소리 파일 이어 듣기 (Windows 의 재생 기능)</summary>
    static class Player
    {
        static System.Windows.Media.MediaPlayer _m; static List<string> _q; static int _i; public static bool On => _m != null;
        public static void Play(Fm f, List<string> l) { Stop(); _q = l; _i = 0; _m = new System.Windows.Media.MediaPlayer(); _m.MediaEnded += (s, e) => { _i++; Next(); }; _m.MediaFailed += (s, e) => { OpLog.Add(Path.GetFileName(_q[_i]) + " — " + e.ErrorException?.Message, true); _i++; Next(); }; Next(); } static void Next() { if (_m == null) return; if (_i >= _q.Count) { Stop(); return; } _m.Open(new Uri(_q[_i])); _m.Play(); OpLog.Add("♪ " + Path.GetFileName(_q[_i])); }
        public static void Stop() { if (_m == null) return; _m.Stop(); _m.Close(); _m = null; }
    }
}

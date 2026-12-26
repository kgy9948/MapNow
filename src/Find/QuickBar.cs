// 단축키로 뜨는 찾기 막대: 화면 위쪽 가운데의 한 줄 + 아래 결과. 파일 · 프로그램 · 간단한 셈. Enter 열기 · Ctrl+Enter 폴더 · Esc 닫기
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow.Find
{
    public sealed partial class QuickBar : Form
    {
        sealed class Item { public string Kind, Title, Sub, Key; public VItem V; public Action Open, Folder; public int At = -1, Len; }
        /// <summary>결과 목록의 그림: 모양 A (ListView_) · B (AlignList)</summary>
        abstract class RowList : Control { public int Sel; public abstract int RowH { get; } /// <summary>목록이나 친 글이 바뀜</summary>
            public virtual void Fresh() => Invalidate(); public virtual bool Busy => false; public virtual int MinRows => 0; }
        readonly Host _h; readonly TextBox _box; readonly RowList _list; readonly BandField _field; readonly GlyphButton _more; /// <summary>모양 B (글자 맞춤)</summary>
        public readonly bool B = Looks.B; readonly Label _foot; List<Item> _items = new List<Item>(), _apps = new List<Item>(), _files = new List<Item>(); Item _calc; CancellationTokenSource _cts; int _gen; bool _open; const int Rows = 8;
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageW(IntPtr h, int m, IntPtr w, string l);
        public QuickBar(Host h)
        {
            _h = h; T.DpiScale = T.FormScale(this); var t = T.Cur; RunLog.Load(); FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; BackColor = t.Surface; KeyPreview = true; Text = I18n.T("찾기 막대"); AutoScaleMode = AutoScaleMode.None; Padding = new Padding(1); DoubleBuffered = true;
            var top = new Panel { Dock = DockStyle.Top, Height = T.Fh(56), BackColor = t.Surface }; _more = new GlyphButton("\uE712", I18n.T("모양 · 설정 (F10)")); _more.Click += (s, e) => MoreMenu(); top.Controls.Add(_more); if (B) { var al = new AlignList(this) { Dock = DockStyle.Fill }; _list = al; _field = al.Field; _box = _field.Box; top.Controls.Add(_field); _box.AccessibleName = I18n.T("찾을 이름"); } else { _box = new TextBox { BorderStyle = BorderStyle.None, BackColor = t.Surface, ForeColor = t.Text, Font = new Font(t.Font.FontFamily, T.Pt(15f)), AccessibleName = I18n.T("찾을 이름") }; top.Controls.Add(_box); _list = new ListView_(this) { Dock = DockStyle.Fill }; }
            top.Resize += (s, e) => { _more.SetBounds(top.Width - T.Dpi(42), (top.Height - T.Dpi(32)) / 2, T.Dpi(32), T.Dpi(32)); if (B) { ((AlignList)_list).Lay(ClientSize.Width - 2); _field.SetBounds(T.Dpi(46), 0, top.Width - T.Dpi(46 + 48), top.Height); } else _box.SetBounds(T.Dpi(54), (top.Height - _box.Height) / 2, top.Width - T.Dpi(54 + 48), _box.Height); }; top.Paint += (s, e) => { using (var f = new Font("Segoe MDL2 Assets", T.Pt(13))) TextRenderer.DrawText(e.Graphics, "\uE721", f, new Rectangle(T.Dpi(10), 0, T.Dpi(40), top.Height), t.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }; if (!B) _box.HandleCreated += (s, e) => SendMessageW(_box.Handle, 0x1501, (IntPtr)1, I18n.T("파일 · 프로그램 · 셈 (12*3)"));
            _foot = new Label { Dock = DockStyle.Bottom, Height = T.Fh(26), BackColor = t.Surface2, ForeColor = t.SubText, Font = t.Small, TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false }; Controls.Add(_list); Controls.Add(_foot); Controls.Add(top); _box.TextChanged += (s, e) => Look(); _foot.Text = Hint;
            Deactivate += (s, e) => { if (_open && !DevShot.On) Dismiss(false); };
        }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ClassStyle |= 0x20000; c.ExStyle |= 0x80; return c; } } protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); try { int r = 2; DwmSetWindowAttribute(Handle, 33, ref r, 4); int d = T.Cur.Dark ? 1 : 0; DwmSetWindowAttribute(Handle, 20, ref d, 4); } catch { } }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using (var p = new Pen(T.Cur.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1); }

        public void Popup()
        {
            var s = Screen.FromPoint(Cursor.Position).WorkingArea; int w = Math.Min(T.Dpi(B ? 860 : 700), s.Width - T.Dpi(40)); if (Info) Info = false; _box.Text = Kit.GetBool("bar.keep", false) ? _box.Text : ""; Fit(); Location = new Point(s.X + (s.Width - w) / 2, s.Y + s.Height / 5); Width = w; _open = true; Show(); Activate(); _box.Focus(); _box.SelectAll(); Hub.I?.Seen(true); if (Programs.All == null || DateTime.UtcNow - Programs.At > TimeSpan.FromMinutes(10)) Programs.Load(() => { if (!IsDisposed && IsHandleCreated) try { BeginInvoke(new Action(Look)); } catch { } });
        }
        /// <summary>숨기기. back = 전에 쓰던 창으로 돌아감</summary>
        public void Dismiss(bool back) { if (!_open) return; _open = false; _cts?.Cancel(); Hide(); (_list as AlignList)?.Settle(); if (back) _h?.GiveBack(); else Hub.I?.Seen(_h?.Main?.Visible == true && _h.Main.Page == "search"); }
        void Fit() { int n = Math.Max(_items.Count > 0 ? _list.MinRows : 0, Math.Min(Rows, _items.Count)), want = T.Fh(56) + (n > 0 ? n * _list.RowH + T.Dpi(8) + T.Fh(26) : _box.TextLength > 0 ? T.Fh(26) : 0) + 2; if (want < Height && Visible && _list.Busy) return;   /* 줄이 사라지는 동안은 그대로 두었다가 다 끝난 뒤에 줄임 */ Height = want; _foot.Visible = _box.TextLength > 0; }
        public string Said { get => _box.Text; set => _box.Text = value; } public int Count => _items.Count; public string TitleOf(int i) => _items[i].Title;

        // ── 찾기 ──
        void Look()
        {
            _cts?.Cancel(); var q = _box.Text.Trim(); int g = ++_gen; _calc = null; Read(q); if (q.Length == 0) { _items = new List<Item>(); _files = new List<Item>(); _apps = new List<Item>(); _list.Sel = 0; _list.Fresh(); Fit(); return; } var v = Calc.Try(q); if (v != null) _calc = new Item { Kind = "calc", Key = "calc", Title = "= " + v, Sub = I18n.T("Enter 를 누르면 답을 복사합니다"), Open = () => Clipboard.SetDataObject(v, true, 5, 60) }; _apps = Programs.Find(q).Take(4).Select(a => new Item { Kind = "app", Key = "app:" + a.Id, Title = a.Name, Sub = I18n.T("프로그램"), V = new VItem { Name = a.Name, Path = "shell:AppsFolder\\" + a.Id, Tag = "app" }, Open = () => { RunLog.Ran("app:" + a.Id); Programs.Start(a); } }).ToList(); foreach (var i in _apps) Mark(i, false); foreach (var i in _files) Mark(i, true); Mix(g);
            _cts = new CancellationTokenSource(); var ct = _cts.Token; var x = Hub.I?.X ?? SearchView.DemoX; if (x == null) return; Task.Run(() => { try { var r = Best(x, q, ct); if (ct.IsCancellationRequested) return; BeginInvoke(new Action(() => { if (g != _gen || IsDisposed) return; _files = r.Select(f => new Item { Kind = "file", Key = f.Path, Title = f.Name, Sub = f.Extra, V = f, Open = () => { RunLog.Ran(f.Path); Fm.Start(f.Path, "", Path.GetDirectoryName(f.Path)); }, Folder = () => { RunLog.Ran(f.Path); Kit.Reveal(f.Path); } }).ToList(); foreach (var i in _files) Mark(i, false); Mix(g); })); } catch (OperationCanceledException) { } catch (InvalidOperationException) { } catch (QueryError) { } catch (Exception ex) { Kit.Log("막대: " + ex.Message); } });
        }
        void Mix(int g) { var old = _list.Sel; _items = (_calc != null ? new[] { _calc } : new Item[0]).Concat(_apps).Concat(_files).Take(Rows).ToList(); _list.Sel = Math.Min(old, Math.Max(0, _items.Count - 1)); if (_items.Count > 0 && old >= _items.Count) _list.Sel = 0; if (_items.Count == 0 && Info) Info = false; _list.Fresh(); Fit(); if (_items.Count == 0) _foot.Text = I18n.T(Hub.I != null && !Hub.I.Loaded ? "색인을 여는 중…" : "찾는 이름이 없습니다."); else _foot.Text = Hint; }
        static readonly string[] Dull = { "\\windows\\", "\\node_modules\\", "\\appdata\\", "\\$recycle.bin\\", "\\programdata\\", "\\.git\\", "\\program files", "\\obj\\", "\\cache" };
        /// <summary>가장 그럴듯한 몇 개: 이름이 똑같음 · 앞에서 맞음 · 자주 연 것 · 최근 것 · 얕은 곳이 먼저, 시스템 폴더 안은 뒤로</summary>
        public static List<VItem> Best(Index x, string q, CancellationToken ct, int max = Rows)
        {
            var opt = new QOpt(); var pick = new List<(double s, VItem v)>(); var words = q.Split(' ').Where(w => w.Length > 0).ToArray(); string main = Names.Fold(words[0]); void Take(Result r, int lim) { x.Lock.EnterReadLock(); try { if (r.Epoch != x.Epoch) return; for (int i = 0; i < Math.Min(lim, r.Ids.Length); i++) { if ((i & 1023) == 0) ct.ThrowIfCancellationRequested(); int e = r.Ids[i]; if (x.IsDead(e) || x.Parent(e) < 0) continue; var n = x.Name(e); double s = Score(n, main, q, x.IsDir(e), x.Written(e)); if (pick.Count >= 400 && s < 30) continue; var v = new VItem { Name = n, Path = x.FullPath(e), Dir = x.IsDir(e), Attr = x.Attr(e), Size = x.Size(e), Time = Index.Time(x.Written(e)), Created = Index.Time(x.Created(e)), Extra = x.Folder(e) }; var low = v.Path.ToLowerInvariant(); foreach (var d in Dull) if (low.Contains(d)) { s -= 34; break; } s -= Math.Min(14, v.Path.Count(c => c == '\\') * 1.4); s += RunLog.Weight(v.Path); pick.Add((s, v)); } } finally { x.Lock.ExitReadLock(); } }
            bool plain = q.IndexOfAny("\"|<>!*?:\\/".ToCharArray()) < 0; if (plain) Take(Search.Run(x, Query.Parse("startwith:" + q, opt), "time", true, false, ct, RunLog.I), 6000); Take(Search.Run(x, Query.Parse(q, opt), "time", true, false, ct, RunLog.I), 20000);
            return pick.OrderByDescending(p => p.s).ThenBy(p => p.v.Name.Length).GroupBy(p => p.v.Path).Select(g => g.First().v).Take(max).ToList();
        }
        static double Score(string name, string w, string all, bool dir, uint t) { var n = Names.Fold(name); double s = 0; int i = Names.HasCho(w) ? Names.FindCho(n, w) : n.IndexOf(w, StringComparison.Ordinal); var bare = dir ? n : Path.GetFileNameWithoutExtension(n.Replace('"', '_').Replace('<', '_').Replace('>', '_').Replace('|', '_')); if (n == Names.Fold(all) || bare == Names.Fold(all)) s += 60; if (i == 0) s += 34; else if (i > 0 && !char.IsLetterOrDigit(n[i - 1])) s += 20; s += 10.0 * w.Length / Math.Max(1, n.Length); if (dir) s += 6; double days = (DateTime.Now - Index.Time(t)).TotalDays; s += days < 3 ? 12 : days < 30 ? 7 : days < 365 ? 3 : 0; return s; }

        // ── 키 ──
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            switch (k)
            {
                case Keys.Escape: if (Info) { Info = false; return true; } Dismiss(true); return true; case Keys.F10: case Keys.Shift | Keys.F10: case Keys.Apps: MoreMenu(); return true; case Keys.Down: Move_(1); return true; case Keys.Up: Move_(-1); return true; case Keys.PageDown: Move_(Rows); return true; case Keys.PageUp: Move_(-Rows); return true; case Keys.Enter: Go(false); return true; case Keys.Control | Keys.Enter: Go(true); return true;
                case Keys.Tab: case Keys.Shift | Keys.Tab: if (B) { if (_items.Count > 0) Info = !Info; return true; } BigWindow(); return true; case Keys.Control | Keys.Tab: case Keys.Control | Keys.Shift | Keys.Tab: BigWindow(); return true; case Keys.Control | Keys.C: if (_box.SelectionLength > 0 || Sel?.V == null || Sel.Kind != "file") break; ClipX.Put(new[] { Sel.V }, false); return true; case Keys.Control | Keys.Shift | Keys.C: if (Sel?.Kind != "file") break; Clipboard.SetDataObject(Sel.V.Path, true, 5, 60); return true;
            }
            return base.ProcessCmdKey(ref m, k);
        }
        void SearchViewText(string q) { foreach (Form f in Application.OpenForms) if (f is SearchWindow w && w.Visible) w.View.SetText(q); }
        Item Sel => _list.Sel < _items.Count ? _items[_list.Sel] : null; void Move_(int d) { if (_items.Count == 0) return; _list.Sel = d == 1 && _list.Sel == _items.Count - 1 ? 0 : d == -1 && _list.Sel == 0 ? _items.Count - 1 : Math.Max(0, Math.Min(_items.Count - 1, _list.Sel + d)); _list.Invalidate(); if (Info) _foot.Text = Hint; }
        void Go(bool folder) { var i = Sel; if (i == null) return; RunLog.Said(_box.Text); Dismiss(false); try { if (folder && i.Folder != null) i.Folder(); else i.Open(); } catch (Exception ex) { Kit.Log("막대: " + ex.Message); Dialogs.Error(null, ex.Message); } }

        sealed class ListView_ : RowList
        {
            readonly QuickBar _b; public override int RowH => T.Fh(46); public ListView_(QuickBar b) { _b = b; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); SetStyle(ControlStyles.Selectable, false); Icons.Ready += R; AccessibleRole = AccessibleRole.List; } void R() { try { if (IsHandleCreated) BeginInvoke(new Action(Invalidate)); } catch { } } protected override void Dispose(bool d) { if (d) Icons.Ready -= R; base.Dispose(d); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var t = T.Cur; var g = e.Graphics; g.Clear(t.Surface); Theme.HQ(g); const TextFormatFlags F = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding; for (int i = 0; i < _b._items.Count; i++)
                {
                    var it = _b._items[i]; var r = new Rectangle(T.Dpi(6), T.Dpi(4) + i * RowH, Width - T.Dpi(12), RowH); if (i == Sel) using (var p = Theme.RoundRect(r, T.Dpi(7))) using (var b = new SolidBrush(Kit.Mix(t.Surface, t.Accent, t.Dark ? 0.32 : 0.18))) g.FillPath(b, p); int z = T.Dpi(28); var ir = new Rectangle(r.X + T.Dpi(10), r.Y + (r.Height - z) / 2, z, z);
                    if (it.Kind == "calc") using (var f = new Font("Segoe MDL2 Assets", T.Pt(14))) TextRenderer.DrawText(g, "\uE8EF", f, ir, t.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); else { var im = it.Kind == "app" ? Programs.Icon(it.V.Path) : Icons.Get(it.V, true); if (im != null) g.DrawImage(im, ir); }
                    int tx = ir.Right + T.Dpi(12), w = r.Right - tx - T.Dpi(10); TextRenderer.DrawText(g, it.Title, it.Kind == "calc" ? t.Header : t.Font, new Rectangle(tx, r.Y + T.Dpi(4), w, it.Kind == "calc" ? T.Fh(26) : T.Fh(20)), t.Text, F); TextRenderer.DrawText(g, it.Sub, t.Small, new Rectangle(tx, r.Bottom - T.Fh(20), w, T.Fh(16)), t.SubText, (it.Kind == "file" ? TextFormatFlags.PathEllipsis : TextFormatFlags.EndEllipsis) | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }
            }
            int Hit(Point p) { int i = (p.Y - T.Dpi(4)) / RowH; return p.Y >= T.Dpi(4) && i < _b._items.Count ? i : -1; } Point _last; protected override void OnMouseMove(MouseEventArgs e) { if (e.Location == _last) return; _last = e.Location; int i = Hit(e.Location); if (i >= 0 && i != Sel) { Sel = i; Invalidate(); } } protected override void OnMouseUp(MouseEventArgs e) { int i = Hit(e.Location); if (i < 0) return; Sel = i; if (e.Button == MouseButtons.Left) _b.Go((ModifierKeys & Keys.Control) != 0); }
        }
    }

    /// <summary>시작 메뉴의 프로그램들 (스토어 앱까지)</summary>
    public static class Programs
    {
        public sealed class App_ { public string Name, Id, Fold; } public static volatile List<App_> All; public static DateTime At; static int _busy; static readonly Dictionary<string, Image> _ic = new Dictionary<string, Image>();
        public static void Load(Action done)
        {
            if (App.Test.Length > 0) { All = new[] { "Photo Studio", "My Photo Book", "사진 편집기", "Report Writer", "메모장" }.Select((n, i) => new App_ { Name = n, Id = "test" + i, Fold = Names.Fold(n) }).ToList(); At = DateTime.UtcNow; done?.Invoke(); return; }   // 시험 사본에는 이 PC 의 프로그램 이름이 나오지 않게
            if (Interlocked.Exchange(ref _busy, 1) == 1) return; var th = new Thread(() => { try { var l = new List<App_>(); dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic f = sh.NameSpace("shell:AppsFolder"); if (f != null) foreach (dynamic i in f.Items()) { string n = i.Name, p = i.Path; if (!string.IsNullOrEmpty(n) && !string.IsNullOrEmpty(p)) l.Add(new App_ { Name = n, Id = p, Fold = Names.Fold(n) }); } All = l; At = DateTime.UtcNow; done?.Invoke(); } catch (Exception ex) { Kit.Log("프로그램 목록: " + ex.Message); All = All ?? new List<App_>(); At = DateTime.UtcNow; } finally { _busy = 0; } }) { IsBackground = true, Name = "apps" }; th.SetApartmentState(ApartmentState.STA); th.Start();
        }
        public static IEnumerable<App_> Find(string q)
        {
            var l = All; if (l == null || q.IndexOfAny("\\:*?\"<>|".ToCharArray()) >= 0) return new App_[0]; var qs = new[] { Names.Fold(q), Names.ToHangul(q), Names.ToLatin(q) }.Where(x => x != null).ToList(); return l.Select(a => (a, s: qs.Max(w => Score(a, w)))).Where(x => x.s > 0).OrderByDescending(x => x.s + RunLog.Weight("app:" + x.a.Id)).ThenBy(x => x.a.Name.Length).Select(x => x.a);
        }
        static int Score(App_ a, string w) { int i = Names.HasCho(w) ? Names.FindCho(a.Fold, w) : a.Fold.IndexOf(w, StringComparison.Ordinal); if (i == 0) return a.Fold.Length == w.Length ? 60 : 40; if (i > 0 && !char.IsLetterOrDigit(a.Fold[i - 1])) return 25; if (i > 0 && w.Length >= 3) return 10; if (w.Length >= 2) { var ini = new string(a.Fold.Split(' ', '-').Where(p => p.Length > 0).Select(p => p[0]).ToArray()); if (ini.StartsWith(w)) return 18; } return 0; }
        public static void Start(App_ a) { if (App.Test.Length > 0) { Kit.Log("시험: 프로그램을 켜지 않음"); return; } using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"shell:AppsFolder\\" + a.Id + "\"") { UseShellExecute = false })) { } }
        public static Image Icon(string p) { if (App.Test.Length > 0) return null; lock (_ic) { if (_ic.TryGetValue(p, out var im)) return im; _ic[p] = null; } ThreadPool.QueueUserWorkItem(_ => { var im = Icons.ShellImage(p, 48); lock (_ic) _ic[p] = im; Icons.Poke(); }); return null; }
    }

    /// <summary>간단한 셈: + - * / % ^ ( ) · 소수 · sqrt 같은 함수 · 100의 15%</summary>
    public static class Calc
    {
        public static string Try(string s)
        {
            if (s.Length < 2 || s.Length > 200 || !s.Any(char.IsDigit) || !s.Any(c => "+-*/^%×÷(".IndexOf(c) >= 0)) return null; if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^\s*-?[\d.,]+\s*$|^\d{4}[-/.]\d{1,2}([-/.]\d{1,2})?$|^0\d*(-\d+)+$|^\d+(-\d{3,})+$")) return null;
            try { var p = new P { S = s.Replace(",", "").Replace("×", "*").Replace("÷", "/").Replace(" ", "").TrimEnd('=').ToLowerInvariant() }; double v = p.Sum(); if (p.I != p.S.Length || double.IsNaN(v) || double.IsInfinity(v)) return null; if (Math.Abs(v) < 1e15 && Math.Abs(v - Math.Round(v)) < 1e-9 * Math.Max(1, Math.Abs(v))) return Math.Round(v).ToString("0", CultureInfo.InvariantCulture); return v.ToString("G12", CultureInfo.InvariantCulture); } catch (FormatException) { return null; }
        }
        sealed class P
        {
            public string S; public int I; int _d; char C => I < S.Length ? S[I] : '\0'; public double Sum() { if (++_d > 100) throw new FormatException(); double v = Mul(); while (C == '+' || C == '-') { char o = S[I++]; double r = Mul(); if (I > 0 && S[I - 1] == '%' && _pct) { r = v * r; } v = o == '+' ? v + r : v - r; } _d--; return v; } bool _pct;
            double Mul() { double v = Pow(); while (C == '*' || C == '/' || C == '(') { char o = C; if (o != '(') I++; double r = Pow(); v = o == '/' ? v / r : v * r; } return v; } double Pow() { double v = Un(); if (C == '^') { I++; v = Math.Pow(v, Pow()); } return v; } double Un() { if (++_d > 100) throw new FormatException(); try { if (C == '-') { I++; return -Pow(); } if (C == '+') { I++; return Pow(); } double v = Atom(); _pct = false; while (C == '%') { char n = I + 1 < S.Length ? S[I + 1] : '\0'; if (char.IsDigit(n) || n == '(') { I++; double r = Un(); return v % r; } I++; v /= 100; _pct = true; } return v; } finally { _d--; } }
            double Atom() { if (C == '(') { I++; double v = Sum(); if (C == ')') I++; else if (I < S.Length) throw new FormatException(); return v; } int a = I; while (char.IsLetter(C)) I++; if (I > a) { var f = S.Substring(a, I - a); if (f == "pi" || f == "π") return Math.PI; if (f == "e") return Math.E; if (C != '(') throw new FormatException(); double x = Atom(); switch (f) { case "sqrt": return Math.Sqrt(x); case "sin": return Math.Sin(x); case "cos": return Math.Cos(x); case "tan": return Math.Tan(x); case "log": return Math.Log10(x); case "ln": return Math.Log(x); case "abs": return Math.Abs(x); case "round": return Math.Round(x); default: throw new FormatException(); } } while (char.IsDigit(C) || C == '.') I++; if (I == a) throw new FormatException(); return double.Parse(S.Substring(a, I - a), CultureInfo.InvariantCulture); }
        }
    }
}

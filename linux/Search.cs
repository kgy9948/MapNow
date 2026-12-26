// SwiftSearch: 찾기 화면 (모양 A = 목록, B = 글자 맞춤) · 찾기 막대 · 프로그램 찾기
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NowKit;
using NowKit.UI;
using Path = System.IO.Path;

namespace MapNow.Find
{
    static class Finder
    {
        public const int Max = 5000; public static Hub Demo = null;   // 그림용으로 지어낸 색인
        public static Found Of(Index x, int e, Query q) { string p = x.OnDisk(e), n = x.Name(e); uint a = x.Attr(e); bool d = x.IsDir(e); return new Found { Key = p, Name = n, Path = p, Folder = Path.GetDirectoryName(p) ?? "/", Dir = d, Link = (a & 0x400) != 0, Icon = Icons.Of(n, d, (a & 0x400) != 0), Size = d ? -1 : x.Size(e), Time = x.Written(e), Attr = a, Q = q }; }
        public static (List<Found> l, Result r) Run(Hub h, string text, QOpt o, string filter, string sort, bool desc, CancellationToken ct, Action<Result> part = null) { var r = h.Find(text, o, filter, sort, desc, ct, part); return (Take(h, r), r); }
        public static List<Found> Take(Hub h, Result r) { var x = h.X; x.Lock.EnterReadLock(); try { return r.Epoch != x.Epoch ? new() : r.Ids.Take(Max).Where(e => !x.IsDead(e)).Select(e => Of(x, e, r.Q)).ToList(); } finally { x.Lock.ExitReadLock(); } }

        static readonly string[] Dull = { "/node_modules/", "/.cache/", "/.git/", "/usr/share/", "/usr/lib", "/var/", "/proc/", "/obj/", "/.local/share/", "/.config/", "/.var/", "/etc/", "/opt/", "/usr/src/", "/usr/include/" };
        /// <summary>막대에 보일 가장 그럴듯한 몇 개: 이름이 똑같음 · 앞에서 맞음 · 자주 연 것 · 최근 것 · 얕은 곳이 먼저, 시스템 폴더 안은 뒤로</summary>
        public static List<Found> Best(Hub h, string q, CancellationToken ct, int max)
        {
            var opt = new QOpt(); var x = h.X; var pick = new Dictionary<int, double>(); string main = Names.Fold(q.Split(' ').First(w => w.Length > 0)), all = Names.Fold(q); uint now = Index.Sec(DateTime.UtcNow.ToFileTimeUtc()); Query qq = null; void Add(string s, int lim)
            {
                var r = h.Find(s, opt, null, "time", true, ct); qq ??= r.Q; x.Lock.EnterReadLock(); try
                {
                    if (r.Epoch != x.Epoch) return; for (int i = 0; i < Math.Min(lim, r.Ids.Length); i++)
                    {
                        if ((i & 1023) == 0) ct.ThrowIfCancellationRequested(); int e = r.Ids[i]; if (x.IsDead(e) || pick.ContainsKey(e)) continue; string n = Names.Fold(x.Name(e)), p = x.OnDisk(e); int at = Names.HasCho(main) ? Names.FindCho(n, main) : n.IndexOf(main, StringComparison.Ordinal); string bare = x.IsDir(e) || n.LastIndexOf('.') <= 0 ? n : n.Substring(0, n.LastIndexOf('.')); double sc = n == all || bare == all ? 60 : 0; if (at == 0) sc += 30; else if (at > 0 && !char.IsLetterOrDigit(n[at - 1])) sc += 15;
                        double days = Math.Max(0, (double)now - x.Written(e)) / 86400; sc += Math.Max(0, 14 - 4 * Math.Log2(1 + days)); sc -= 1.5 * p.Count(c => c == '/'); if (Dull.Any(d => p.Contains(d))) sc -= 40; else if (p.Contains("/.")) sc -= 18; if (p.StartsWith(Kit.Home + "/")) sc += 10; sc += RunLog.Weight(p); if (x.IsDir(e)) sc += 4; pick[e] = sc;
                    }
                }
                finally { x.Lock.ExitReadLock(); }
            }
            Query show = Query.Parse(q, opt); if (q.IndexOfAny("\"|<>!*?:\\/".ToCharArray()) < 0) Add("startwith:" + q, 6000); Add(q, 20000); x.Lock.EnterReadLock(); try { return pick.OrderByDescending(p => p.Value).Take(max).Where(p => !x.IsDead(p.Key)).Select(p => Of(x, p.Key, show)).ToList(); } finally { x.Lock.ExitReadLock(); }
        }
        public static void Open(Found f) { if (f.Open != null) { f.Open(); return; } RunLog.Ran(f.Path); RunLog.Changed(); if (f.Dir) MainWindow.I?.OpenFolder(f.Path); else Kit.Open(f.Path); }
        public static void Folder(Found f) { if (f.Path == null) return; RunLog.Ran(f.Path); if (MainWindow.I != null) { NowApp.ShowMain(); MainWindow.I.OpenFolder(f.Folder, f.Path); } else Kit.Reveal(f.Path); }
    }

    /// <summary>앱 메뉴의 프로그램들 (.desktop)</summary>
    static class Programs
    {
        public sealed class App_ { public string Name, Fold, Alt, Id, File, Exec; public bool Term; } static List<App_> _all; static DateTime _at; static readonly object K = new();
        public static List<App_> All()
        {
            lock (K) if (_all != null && DateTime.UtcNow - _at < TimeSpan.FromMinutes(5)) return _all; var seen = new HashSet<string>(); var l = new List<App_>(); string lang = I18n.En ? null : "ko", desk = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? ""; foreach (var dir in (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } d ? d : "/usr/local/share:/usr/share").Split(':').Prepend(Kit.DataHome).Append("/var/lib/flatpak/exports/share").Append(Path.Combine(Kit.DataHome, "flatpak/exports/share")).Append("/var/lib/snapd/desktop").Distinct())
            {
                string top = Path.Combine(dir, "applications"); if (!Directory.Exists(top)) continue; try
                {
                    foreach (var f in Directory.EnumerateFiles(top, "*.desktop", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })) { string id = f.Substring(top.Length + 1).Replace('/', '-'); if (!seen.Add(id)) continue; string n = null, loc = null, ex = null; bool hide = false, term = false, main = false; foreach (var s in File.ReadLines(f)) { if (s.StartsWith("[")) { if (main) break; main = s.StartsWith("[Desktop Entry]"); continue; } if (!main) continue; if (s.StartsWith("Name=")) n = s.Substring(5); else if (lang != null && s.StartsWith("Name[" + lang + "]=")) loc = s.Substring(s.IndexOf('=') + 1); else if (s.StartsWith("Exec=")) ex = s.Substring(5); else if (s is "NoDisplay=true" or "Hidden=true") hide = true; else if (s == "Terminal=true") term = true; else if (s.StartsWith("Type=") && s != "Type=Application") hide = true; else if (s.StartsWith("OnlyShowIn=") && !desk.Split(':').Any(z => z.Length > 0 && s.Contains(z))) hide = true; } if (!hide && n != null && ex != null) l.Add(new App_ { Name = loc ?? n, Fold = Names.Fold(loc ?? n), Alt = loc == null ? null : Names.Fold(n), Id = id, File = f, Exec = ex, Term = term }); }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            lock (K) { _all = l; _at = DateTime.UtcNow; } return l;
        }
        static int Score(string n, string w) { if (n == null) return 0; int i = Names.HasCho(w) ? Names.FindCho(n, w) : n.IndexOf(w, StringComparison.Ordinal); if (i == 0) return n.Length == w.Length ? 60 : 40; if (i > 0 && !char.IsLetterOrDigit(n[i - 1])) return 25; return i > 0 && w.Length >= 3 ? 10 : 0; }
        public static List<Found> Find(string q, int max) { if (q.IndexOfAny("/:*?\"<>|".ToCharArray()) >= 0) return new(); var ws = new[] { Names.Fold(q), Names.ToHangul(q), Names.ToLatin(q) }.Where(x => !string.IsNullOrEmpty(x)).ToList(); var qq = Query.Parse(q, new QOpt()); return All().Select(a => (a, s: ws.Max(w => Math.Max(Score(a.Fold, w), Score(a.Alt, w) - 1)))).Where(x => x.s > 0).OrderByDescending(x => x.s + RunLog.Weight("app:" + x.a.Id)).ThenBy(x => x.a.Name.Length).Take(max).Select(x => new Found { Kind = "app", Key = "app:" + x.a.Id, Name = x.a.Name, Icon = "apps", Folder = I18n.T("프로그램"), Q = qq, Open = () => Start(x.a) }).ToList(); }
        static void Start(App_ a) { RunLog.Ran("app:" + a.Id); RunLog.Changed(); if (Kit.Which("gio") is { } g) { Kit.Spawn(g, "launch", a.File); return; } if (Kit.Which("gtk-launch") is { } k) { Kit.Spawn(k, a.Id); return; } Kit.Spawn("/bin/sh", "-c", Regex.Replace(a.Exec, "%[a-zA-Z]", "").Replace("%%", "%")); }
    }

    /// <summary>큰 찾기 화면</summary>
    sealed class SearchView : DockPanel
    {
        readonly TInput _box; readonly LineField _field; readonly LineList _lines; readonly TList _list; readonly TextBlock _foot; readonly bool _b = Modes.LineUp; readonly QOpt _opt = new(); CancellationTokenSource _cts; int _gen; string _filter = "", _sort = "name"; bool _desc; static string _last = ""; long _seen; readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(400) }; Hub H => Finder.Demo ?? Hub.Start();
        static readonly (string name, string q)[] Kinds = { ("모두", ""), ("폴더", "folder:"), ("문서", "doc:"), ("그림", "pic:"), ("영상", "video:"), ("소리", "audio:"), ("압축", "zip:") }; static int _kind; static bool _case, _path, _rx;
        public SearchView()
        {
            _opt.Case = _case; _opt.Path = _path; _opt.Regex = _rx; var kind = new TSegment(Kinds.Select(k => k.name).ToArray()) { SelectedIndex = _kind }; kind.SelectedIndexChanged += (s, e) => { _kind = kind.SelectedIndex; Look(false); }; TButton more = null; more = new TButton("", BtnKind.Normal, "more", () => More(more), "더 보기"); _filter = Kinds[_kind].q;
            _foot = new TextBlock { FontSize = T.Small, Foreground = T.SubText, Margin = new Thickness(4, 8, 4, 0), TextTrimming = TextTrimming.CharacterEllipsis }; SetDock(_foot, Dock.Bottom); var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) }; SetDock(more, Dock.Right); more.Margin = new Thickness(8, 0, 0, 0); SetDock(kind, Dock.Right); kind.Margin = new Thickness(10, 0, 0, 0); row.Children.Add(more); SetDock(row, Dock.Top);
            if (_b)
            {
                _lines = new LineList { Empty = "찾을 말을 치세요" }; _field = new LineField(_lines, _opt, 19, "찾을 말") { Height = 52 }; row.Children.Add(kind); kind.HorizontalAlignment = HorizontalAlignment.Left; SetDock(kind, Dock.Left); kind.Margin = default; var p = new DockPanel { Children = { _field, _lines } }; SetDock(_field, Dock.Top); Children.Add(row); Children.Add(_foot); Children.Add(new Border { Background = T.Surface, BorderBrush = T.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(T.CardRadius), ClipToBounds = true, Child = p }); _field.Said += () => Look(false); _lines.Opened += Finder.Open; _lines.SelChanged += Foot; Menus.Context(_lines, Items); MapNow.Drag.From(_lines, o => o == _lines, Paths);
            }
            else
            {
                row.Children.Add(kind); _box = new TInput(2000, "찾을 말 — 이름의 일부 · 초성 · *.jpg · 크기 size:>100mb · 날짜 dm:today · 내용 content:") { HorizontalAlignment = HorizontalAlignment.Stretch, Width = double.NaN }; row.Children.Add(_box); Children.Add(row); Children.Add(_foot); _list = new TList { EmptyText = "찾을 말을 치세요", Sortable = false }; _list.Col("이름", 330).Col("폴더", 330).Col("크기", 84, 1).Col("수정한 날짜", 130); _list.SetRowHeight(30); Children.Add(_list); _box.TextChanged += (s, e) => Look(false); _list.RowActivated += r => Finder.Open((Found)r.Tag); _list.SelectionChanged += Foot; Menus.Context(_list, Items); MapNow.Drag.From(_list.Box, o => (o as Control)?.DataContext is TRow, Paths);
            }
            Input.Text = _last; Input.AddHandler(KeyDownEvent, Keys, RoutingStrategies.Tunnel); AddHandler(KeyDownEvent, ListKeys, RoutingStrategies.Bubble); AttachedToVisualTree += (s, e) => { var h = H; h.Changed += Ch; h.StateChanged += St; _on = h; h.Fresh(); Look(false); Dispatcher.UIThread.Post(() => { Input.Focus(); Input.SelectAll(); }, DispatcherPriority.Loaded); }; DetachedFromVisualTree += (s, e) => { if (_on != null) { _on.Changed -= Ch; _on.StateChanged -= St; } _cts?.Cancel(); _wait.Stop(); RunLog.Said(_last); RunLog.Changed(); }; _wait.Tick += (s, e) => { _wait.Stop(); Look(true); };
        }
        Hub _on; TextBox Input => _b ? _field.Box : _box; void Ch() => Dispatcher.UIThread.Post(() => { if (!_wait.IsEnabled) _wait.Start(); }); void St() => Dispatcher.UIThread.Post(() => { if (H.State == HubState.Reading && Environment.TickCount64 - _seen > 700) { _seen = Environment.TickCount64; Look(true); } Foot(); });
        public void Say(string q) { Input.Text = q; Input.CaretIndex = q.Length; Input.Focus(); }
        List<Found> Chosen() => _b ? _lines.Chosen : _list.SelectedRows.Select(r => (Found)r.Tag).ToList(); List<string> Paths() => Chosen().Where(f => f.Path != null).Select(f => f.Path).ToList(); long _n; double _ms;
        void Look(bool keep)
        {
            string q = _b ? _field.Text : _box.Text ?? ""; _last = q; _filter = Kinds[_kind].q; _cts?.Cancel(); int g = ++_gen; if (q.Trim().Length == 0 && _filter.Length == 0) { _n = 0; _say = null; Show_(new(), null, keep); return; } var c = _cts = new CancellationTokenSource(); var h = H; var o = _opt.Clone(); string f = _filter, s = _sort; bool d = _desc; Task.Run(() =>
            {
                try { var (l, r) = Finder.Run(h, q, o, f.Length > 0 ? f : null, s, d, c.Token, part => { var pl = Finder.Take(h, part); Dispatcher.UIThread.Post(() => { if (g == _gen) { _n = part.Ids.Length; _say = I18n.F("파일 안을 보는 중… 지금까지 {0}개", part.Ids.Length.ToString("N0")); Show_(pl, part.Q, true); } }); }); Dispatcher.UIThread.Post(() => { if (g != _gen) return; _n = r.Ids.Length; _ms = r.Ms; _say = null; Show_(l, r.Q, keep); }); }
                catch (OperationCanceledException) { } catch (QueryError ex) { Dispatcher.UIThread.Post(() => { if (g == _gen) { _n = 0; _say = I18n.T(ex.Message); Show_(new(), null, false); } }); } catch (Exception ex) { Kit.Log("찾기: " + ex); }
            });
        }
        string _say;
        void Show_(List<Found> l, Query q, bool keep)
        {
            string none = _last.Trim().Length == 0 ? "찾을 말을 치세요" : H.State == HubState.Reading ? "아직 읽는 중입니다" : "맞는 것이 없습니다"; if (_b) { _lines.Empty = none; _lines.Set(l, q, keep); } else { _list.EmptyText = none; var was = keep ? _list.SelectedRows.Select(r => ((Found)r.Tag).Path).ToHashSet() : null; _list.SetRows(l.Select(f => new TRow(f, f.Name, KitWindow.Tilde(f.Folder), f.Size < 0 ? "" : Kit.Size(f.Size), f.Time == 0 ? "" : Index.Time(f.Time).ToString("yyyy-MM-dd HH:mm")) { Icon = f.Icon, IconBrush = f.Dir ? T.Accent : null })); if (was is { Count: > 0 }) foreach (var r in _list.Rows) if (was.Contains(((Found)r.Tag).Path)) _list.Box.SelectedItems.Add(r); } Foot();
        }
        void Foot()
        {
            var h = H; string s = h.State == HubState.Reading ? I18n.F("처음 읽는 중… {0}개", h.Seen.ToString("N0")) : I18n.F("{0}개에서 찾음", h.X.Alive.ToString("N0")); if (_say != null) s = _say; else if (_n > 0) s = I18n.F("{0}개", _n.ToString("N0")) + (_n > Finder.Max ? " " + I18n.F("(처음 {0}개만 보임)", Finder.Max.ToString("N0")) : "") + " · " + _ms.ToString("0") + " ms · " + s; var c = Chosen(); if (c.Count > 1) s = I18n.F("{0}개 고름", c.Count) + " · " + s; else if (c.Count == 1 && c[0].Path != null) s = KitWindow.Tilde(c[0].Path) + "   ·   " + s; _foot.Text = s;
        }
        void More(Control at) => Menus.Show(at, (_case ? "✓ 대소문자 구분" : "대소문자 구분", null, () => { _case = _opt.Case = !_case; Look(false); }), (_path ? "✓ 경로까지 찾기" : "경로까지 찾기", null, () => { _path = _opt.Path = !_path; Look(false); }), (_rx ? "✓ 정규식" : "정규식", null, () => { _rx = _opt.Regex = !_rx; Look(false); }), (null, null, null), ("이름 순서", "sort", () => Sort("name", false)), ("최근 것 먼저", "clock", () => Sort("time", true)), ("큰 것 먼저", "sort", () => Sort("size", true)), ("폴더 순서", "folder", () => Sort("path", false)), (null, null, null), ("지난 찾기…", "history", () => { var l = RunLog.History.Take(20).ToArray(); if (l.Length > 0) Menus.Show(at, l.Select(x => (x, (string)null, (Action)(() => Say(x)))).ToArray()); }), (Modes.LineUp ? "모양 A 로 (목록)" : "모양 B 로 (글자 맞춤)", "eye", () => { Modes.LineUp = !Modes.LineUp; MainWindow.I?.RefreshPage(); }), ("찾기 말 도움말", "info", () => _ = Help(this)));
        void Sort(string s, bool d) { _sort = s; _desc = d; Look(false); }
        public static Task Help(Visual v) => Dialogs.Custom(v, "찾기 말", "Everything 과 같은 말입니다. 빈칸은 '그리고' 입니다.", new[] { "확인" }, b => { foreach (var (a, t) in new[] { ("사진 2025", "둘 다 든 이름"), ("ㅅㅈ", "초성으로"), ("jpg | png", "둘 가운데 하나"), ("!임시", "그 말이 없는 것"), ("*.pdf  ·  보고서?.docx", "별표 · 물음표"), ("문서/ 계약", "'문서' 로 끝나는 폴더 안의 '계약'"), ("size:>100mb  ·  dm:today  ·  dm:2025", "크기 · 고친 날짜"), ("ext:jpg;png  ·  pic:  ·  doc:  ·  folder:", "종류"), ("content:계약금", "파일 안의 글 (느림)"), ("dupe:  ·  empty:", "같은 이름이 또 있는 것 · 빈 폴더"), ("width:>1920", "그림 크기") }) b.Body.Children.Add(new TRowPanel(t, L.Mono(a))); }, 620);
        void Keys(object s, KeyEventArgs e) { if (e.KeyModifiers is not (0 or KeyModifiers.Shift)) return; if (e.Key is Key.Down or Key.Up or Key.PageDown or Key.PageUp) { e.Handled = true; if (_b) { int d = e.Key switch { Key.Down => 1, Key.Up => -1, Key.PageDown => _lines.PageRows, _ => -_lines.PageRows }; _lines.Step(d, e.KeyModifiers == KeyModifiers.Shift); } else { int i = _list.Box.SelectedIndex; i = Math.Clamp(i + (e.Key switch { Key.Down => 1, Key.Up => -1, Key.PageDown => 15, _ => -15 }), 0, Math.Max(0, _list.Rows.Count - 1)); if (_list.Rows.Count > 0) { _list.Box.SelectedIndex = i; _list.Box.ScrollIntoView(i); } } } else if (e.Key == Key.Enter) { e.Handled = true; if (Chosen().FirstOrDefault() is { } f || (f = _b ? _lines.Items.FirstOrDefault() : _list.Rows.FirstOrDefault()?.Tag as Found) != null) { RunLog.Said(_last); Finder.Open(f); } } else if (e.Key == Key.Escape && !string.IsNullOrEmpty(Input.Text)) { e.Handled = true; Input.Text = ""; } }
        void ListKeys(object s, KeyEventArgs e) { if (e.Handled || e.Source is TextBox) return; if (e.Key == Key.Delete) { e.Handled = true; MainWindow.I?.Delete(Paths(), e.KeyModifiers == KeyModifiers.Shift); } else if (e.KeyModifiers == KeyModifiers.Control && e.Key is Key.C or Key.X && e.KeyModifiers == KeyModifiers.Control) { e.Handled = true; _ = Board.Put(this, Paths(), e.Key == Key.X); } else if (e.KeyModifiers == KeyModifiers.Control && e.Key is Key.F or Key.L && e.KeyModifiers == KeyModifiers.Control) { e.Handled = true; Input.Focus(); Input.SelectAll(); } }
        (string, string, Action)[] Items()
        {
            var l = Chosen(); if (l.Count == 0) return null; var f = l[0]; var p = Paths(); return new (string, string, Action)[] { ("열기", "external", () => { foreach (var x in l.Take(20)) Finder.Open(x); }), (I18n.F("{0} 에서 보기", Modes.Command), "folder", () => Finder.Folder(f)), ("파일 관리자에서 보기", "external", () => Kit.Reveal(f.Path)), (null, null, null), ("복사", "copy", () => _ = Board.Put(this, p, false)), ("잘라내기", "extract", () => _ = Board.Put(this, p, true)), ("경로 복사", "text", () => _ = Board.Text(this, string.Join("\n", p))), ("다른 곳으로 복사 · 이동…", "send", () => MainWindow.I?.Send(p)), (null, null, null), ("휴지통으로", "trash", () => MainWindow.I?.Delete(p, false)), ("정보", "info", () => MainWindow.I?.Info(p)) };
        }
    }

    /// <summary>단축키로 뜨는 찾기 막대: 화면 위쪽 가운데의 한 줄과 아래 결과. Enter 열기 · Ctrl+Enter 폴더 · Tab 큰 창(A) / 자세히(B) · Esc 닫기</summary>
    sealed class QuickBar : Window
    {
        const int Rows = 8; readonly bool _b = Modes.LineUp; readonly TextBox _box; readonly LineField _field; readonly LineList _lines; readonly StackPanel _rows = new(); readonly TextBlock _foot; readonly Border _info; List<Found> _l = new(); int _sel, _gen; CancellationTokenSource _cts; bool _gone, _up; static QuickBar _now;
        public static void Toggle() { if (_now != null) { _now.Bye(); return; } _now = new QuickBar(); _now.Show(); _now.Activate(); }
        public QuickBar()
        {
            RunLog.Load(); Hub.Start().Fresh(); Task.Run(Programs.All); Title = I18n.T("찾기 막대"); Icon = NowApp.Icon; WindowDecorations = WindowDecorations.None; ShowInTaskbar = false; Topmost = true; CanResize = false; Width = _b ? 860 : 700; SizeToContent = SizeToContent.Height; Background = T.Surface; FontFamily = NowApp.Font; WindowStartupLocation = WindowStartupLocation.Manual;
            _foot = new TextBlock { FontSize = T.Small, Foreground = T.SubText, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(12, 5, 12, 6), TextTrimming = TextTrimming.CharacterEllipsis }; var foot = new Border { Background = T.Surface2, Child = _foot, IsVisible = false }; _footBar = foot; var g = new StackPanel(); _info = new Border { Background = T.Surface2, Padding = new Thickness(16, 10), IsVisible = false, BorderBrush = T.Border, BorderThickness = new Thickness(0, 1, 0, 0) };
            if (_b) { _lines = new LineList { Wide = false, RowH = 40, Size = 16, Height = 0 }; _field = new LineField(_lines, new QOpt(), 20, "찾기") { Height = 58 }; _box = _field.Box; g.Children.Add(_field); g.Children.Add(_lines); _field.Said += Look; _lines.Opened += f => Go(f, false); _lines.SelChanged += () => { _sel = _lines.Sel; Info(); }; }
            else { _box = new TextBox { FontSize = 20, Height = 56, Padding = new Thickness(6, 0), VerticalContentAlignment = VerticalAlignment.Center, Background = T.Clear, BorderThickness = new Thickness(0), Foreground = T.Text, CaretBrush = T.Accent, PlaceholderText = I18n.T("찾기"), Resources = { ["TextControlBackgroundFocused"] = T.Clear, ["TextControlBackgroundPointerOver"] = T.Clear, ["TextControlBorderThemeThicknessFocused"] = new Thickness(0) } }; var i = new TIcon("search", 22, T.SubText) { Margin = new Thickness(18, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(i, Dock.Left); g.Children.Add(new DockPanel { Children = { i, _box } }); g.Children.Add(_rows); _box.TextChanged += (s, e) => Look(); }
            g.Children.Add(_info); g.Children.Add(foot); Content = new Border { BorderBrush = T.InputBorder, BorderThickness = new Thickness(1), Child = g }; AddHandler(KeyDownEvent, Keys, RoutingStrategies.Tunnel); Opened += (s, e) => { Place(); if (NowApp.LastStart != null) X11Help.Front(this, NowApp.LastStart); Activate(); _box.Focus(); Dispatcher.UIThread.Post(() => { Activate(); _box.Focus(); _up = true; }, DispatcherPriority.Background); }; Deactivated += (s, e) => { if (_up && !Shot.On) Bye(); }; Closed += (s, e) => { _cts?.Cancel(); if (_now == this) _now = null; RunLog.Save(); };
        }
        readonly Border _footBar; void Place() { var s = Screens.ScreenFromWindow(this) ?? Screens.Primary; if (s == null) return; var a = s.WorkingArea; Position = new PixelPoint(a.X + (int)(a.Width - Width * s.Scaling) / 2, a.Y + a.Height / 5); }
        void Bye() { if (_gone) return; _gone = true; Close(); } public void Say(string s) => _box.Text = s;
        void Look()
        {
            _cts?.Cancel(); string q = (_b ? _field.Text : _box.Text ?? "").Trim(); int g = ++_gen; if (q.Length == 0) { Put(new(), null, ""); return; } var c = _cts = new CancellationTokenSource(); var h = Finder.Demo ?? Hub.Start(); Task.Run(() =>
            {
                try { var l = new List<Found>(); if (Calc.Try(q) is { } v) l.Add(new Found { Kind = "calc", Key = "calc", Name = "= " + v, Icon = "plus", Folder = I18n.T("Enter 를 누르면 답을 복사합니다"), Open = () => _ = Copy_(v) }); if (Finder.Demo == null) l.AddRange(Programs.Find(q, 3)); l.AddRange(Finder.Best(h, q, c.Token, Rows)); var show = Query.Parse(q, new QOpt()); Dispatcher.UIThread.Post(() => { if (g == _gen) Put(l.Take(Rows).ToList(), show, q); }); } catch (OperationCanceledException) { } catch (QueryError) { } catch (Exception ex) { Kit.Log("막대: " + ex); }
            });
        }
        async Task Copy_(string s) { await Board.Text((Visual)MainWindow.I ?? this, s); }
        void Put(List<Found> l, Query q, string said)
        {
            _l = l; _sel = Math.Min(_sel, Math.Max(0, l.Count - 1)); if (_b) { _lines.Set(l, q, false); _sel = 0; _lines.Height = l.Count * _lines.RowH; } else Paint(); _footBar.IsVisible = said.Length > 0; var h = Finder.Demo ?? Hub.Start(); _foot.Text = l.Count == 0 && said.Length > 0 ? I18n.T(h.State == HubState.Reading ? "아직 읽는 중입니다" : "맞는 것이 없습니다") : I18n.T(_b ? "Enter 열기 · Ctrl+Enter 폴더 · Tab 자세히 · Ctrl+Tab 큰 창 · Esc 닫기" : "Enter 열기 · Ctrl+Enter 폴더 · Tab 큰 창 · Esc 닫기"); Info();
        }
        void Paint()
        {
            _rows.Children.Clear(); for (int i = 0; i < _l.Count; i++) { var f = _l[i]; int k = i; var ic = new TIcon(f.Icon, 22, f.Dir || f.Kind != "file" ? T.Accent : T.SubText) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) }; DockPanel.SetDock(ic, Dock.Left); var b = new Border { CornerRadius = new CornerRadius(7), Margin = new Thickness(6, 1), Height = 46, Background = i == _sel ? T.Marker : T.Clear, Child = new DockPanel { Children = { ic, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = f.Name, Foreground = T.Text, FontSize = T.FontSize, TextTrimming = TextTrimming.CharacterEllipsis }, new TextBlock { Text = f.Kind == "file" ? Ink.Short(f.Folder, 600, T.Small) : f.Folder, Foreground = T.SubText, FontSize = T.Small, TextTrimming = TextTrimming.CharacterEllipsis } } } } } }; b.PointerPressed += (s, e) => Go(f, false); b.PointerMoved += (s, e) => { var at = e.GetPosition(this); bool still = _at == null || at == _at; _at = at; if (!still && _sel != k && _up) { _sel = k; for (int z = 0; z < _rows.Children.Count; z++) ((Border)_rows.Children[z]).Background = z == _sel ? T.Marker : T.Clear; } }; _rows.Children.Add(b); }
        }
        Point? _at;   // 마우스가 정말 움직였을 때만 고른 줄을 바꿈: 가만히 있는 마우스 아래에 줄이 생겨도 그대로
        bool _open; void Info() { var f = _sel >= 0 && _sel < _l.Count ? _l[_sel] : null; _info.IsVisible = _open && f?.Path != null; if (!_info.IsVisible) return; var p = new StackPanel { Spacing = 3 }; p.Children.Add(L.Bold(f.Name)); p.Children.Add(L.Text(KitWindow.Tilde(f.Folder), true)); var s = Nix.Stat(f.Path); p.Children.Add(L.Text((f.Dir ? I18n.T("폴더") : I18n.T(Icons.Type(VItem.ExtOf(f.Name))) + " · " + Kit.Size(Math.Max(0, f.Size))) + " · " + Index.Time(f.Time).ToString("yyyy-MM-dd HH:mm") + (s is { } x ? " · " + Ops.ModeText(x.Mode) + " · " + Ops.User(x.Uid) : ""), true)); _info.Child = p; }
        void Go(Found f, bool folder) { if (f == null) return; RunLog.Said(_box.Text ?? ""); if (f.Kind == "calc") { f.Open(); Bye(); return; } Bye(); try { if (folder) Finder.Folder(f); else { if (f.Dir) NowApp.ShowMain(); Finder.Open(f); } } catch (Exception ex) { Kit.Log("막대: " + ex.Message); } }
        void Big() { string q = _box.Text ?? ""; Bye(); NowApp.ShowMain(); MainWindow.I?.Find(q); }
        void Keys(object s, KeyEventArgs e)
        {
            bool ctrl = e.KeyModifiers == KeyModifiers.Control; void Step(int d) { if (_l.Count == 0) return; _sel = (_sel + d + _l.Count) % _l.Count; if (_b) _lines.MoveTo(_sel); else Paint(); } switch (e.Key) { case Key.Escape: if (_open) { _open = false; Info(); } else Bye(); break; case Key.Down: Step(1); break; case Key.Up: Step(-1); break; case Key.Enter: Go(_sel < _l.Count ? _l[_sel] : null, ctrl); break; case Key.Tab: if (_b && !ctrl) { _open = !_open; Info(); } else Big(); break; case Key.C when ctrl && string.IsNullOrEmpty(_box.SelectedText) && _sel < _l.Count && _l[_sel].Path != null: _ = Board.Put(this, new[] { _l[_sel].Path }, false); break; default: return; } e.Handled = true;
        }
    }
}

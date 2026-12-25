// 모든 기능 = 명령 하나 (단추 · 메뉴 · 단축키 · 명령 찾기 · 명령 줄이 같은 목록을 씀)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    public sealed class Cmd { public string Id, Cat, Title, Key, Alias; public Action<Fm> Run; public Func<Fm, bool> When, On; }

    public static class Cmds
    {
        public static readonly List<Cmd> All = new List<Cmd>(); static readonly Dictionary<string, Cmd> _by = new Dictionary<string, Cmd>(); static Dictionary<Keys, string> _keys;
        public static Cmd Find(string id) => id != null && _by.TryGetValue(id, out var c) ? c : null;
        static string _cat; static void A(string id, string title, string key, Action<Fm> run, Func<Fm, bool> when = null, Func<Fm, bool> on = null, string alias = null) { title = title.Replace("{S}", Modes.Search.Name).Replace("{M}", Modes.MV.Name); var c = new Cmd { Id = id, Cat = _cat, Title = title, Key = key ?? "", Run = run, When = when, On = on, Alias = alias }; All.Add(c); _by[id] = c; }

        // ── 언제 쓸 수 있는지 ──
        static List<VItem> T_(Fm f) => f.Act.Grid.Targets(); static Place K(Fm f) => Vfs.KindOf(f.Act.Loc);
        static bool Any(Fm f) => K(f) != Place.Home && T_(f).Count > 0; static bool Loc(Fm f) { var t = T_(f); return t.Count > 0 && t.All(v => Vfs.KindOf(v.Path) == Place.Local) && K(f) != Place.Home; }
        static bool FileCur(Fm f) => f.Act.Grid.Current is VItem v && !v.Dir && !v.Up; static bool LocFiles(Fm f) => Loc(f) && T_(f).Any(v => !v.Dir); static bool Here(Fm f) => K(f) == Place.Local; static bool Wr(Fm f) => Vfs.Writable(f.Act.Loc);
        static List<VItem> Files(Fm f) => T_(f).Where(v => !v.Dir).ToList(); static List<string> P(IEnumerable<VItem> v) => v.Select(x => x.Path).ToList();

        static Cmds()
        {
            _cat = "앱";
            A("app.palette", "명령 찾기", "Ctrl+Shift+P", f => Palette.Open(f)); A("app.menu", "모든 명령 보기", "", f => f.Run("app.palette"));
            A("app.keys", "단축키 바꾸기…", "", f => Settings_.Keys_(f)); A("app.user", "내 명령 만들기 · 고치기…", "", f => Settings_.Users(f)); A("app.colors", "파일 색 규칙…", "", f => Settings_.Colors(f));
            A("app.backup", "설정 내보내기…", "", f => Settings_.Export(f)); A("app.restore", "설정 가져오기…", "", f => Settings_.Import(f)); A("app.admin", "관리자로 다시 켜기", "", f => { if (Jobs.Active.Any()) throw new IOException(I18n.T("작업이 끝난 뒤에 다시 켜 주세요.")); FmState.Save(); if (Kit.RelaunchElevated("")) { Kit.Relaunching = true; f.Host.Close(); } }, f => !Kit.IsAdmin); A("app.clearlog", "기록 지우기", "", f => OpLog.Clear());

            _cat = "가기";
            A("nav.up", "위 폴더", "Backspace", f => f.Act.Up(), null, null, "up"); A("nav.back", "뒤로", "Alt+Left", f => f.Act.Back()); A("nav.forward", "앞으로", "Alt+Right", f => f.Act.Forward()); A("nav.root", "맨 위로", "Ctrl+Home", f => { var l = f.Act.Loc; for (string p; (p = Vfs.Parent(l)) != null && p != "pc:";) l = p; f.Act.Go(l); }, f => K(f) != Place.Home, null, "root");
            A("nav.refresh", "새로 고침", "Ctrl+R", f => { if (K(f) == Place.Net) Net.Close(Vfs.NetSite(f.Act.Loc)); f.Act.Reload(); f.Rail.Reload(); Vfs.RefreshDevices(() => f.Post(f.Rail.Reload)); }, null, null, "refresh"); A("nav.goto", "주소 입력", "Ctrl+L", f => f.Act.EditPath()); A("nav.home", "내 PC", "Alt+Home", f => f.Act.Go("pc:"), null, null, "home");
            A("nav.newtab", "새 탭에서 열기", "Ctrl+Up", f => { var v = f.Act.Grid.Current; f.Act.NewTab(v != null && v.Dir ? v.Path : f.Act.Loc); }); A("nav.other", "반대쪽 창에서 열기", "Ctrl+Enter", f => { var v = f.Act.Grid.Current; if (v != null && v.Dir) f.Oth.Go(v.Path); else if (v != null) f.Oth.Go(f.Act.Loc, v.Name); }); A("nav.reveal", "있는 폴더로", "", f => { var v = f.Act.Grid.Current; f.Act.NewTab(Vfs.Parent(v.Path)); f.Act.Tab.Cursor = v.Name; }, f => K(f) == Place.Set && Any(f));
            A("nav.fav", "즐겨찾기에 넣기 · 빼기", "Ctrl+D", f => { Favs.Toggle(f.Act.Loc); f.Rail.Reload(); f.Act.Paint_(); }, null, f => Favs.Has(f.Act.Loc)); A("nav.recent", "최근에 간 곳…", "Ctrl+E", f => Palette.Places(f), null, null, "hist"); A("nav.drives", "드라이브 고르기", "Alt+F1", f => { var m = f.NewMenu(); foreach (var d in DriveInfo.GetDrives()) { var r = d.Name; m.Items.Add(r, null, (s, e) => f.Act.Go(r)); } m.Show(f.Act, new Point(T.Dpi(20), T.Dpi(30))); });
            A("nav.link", "링크가 가리키는 곳으로", "", f => { var t = Links.Target(f.Act.Grid.Current.Path); if (t == null) return; if (Directory.Exists(t)) f.Act.Go(t); else f.Act.Go(Path.GetDirectoryName(t), Path.GetFileName(t)); }, f => Here(f) && f.Act.Grid.Current != null && !f.Act.Grid.Current.Up); A("nav.reg", "레지스트리 열기", "", f => f.Act.Go("reg:"), null, null, "reg");
            A("nav.term", "여기서 PowerShell 열기", "F9", f => Fm.Start("powershell.exe", "-NoLogo", Here(f) ? f.Act.Loc : null), null, null, "ps"); A("nav.cmd", "여기서 명령 프롬프트 열기", "", f => Fm.Start("cmd.exe", "", Here(f) ? f.Act.Loc : null)); A("nav.termadmin", "여기서 PowerShell 열기 (관리자)", "", f => Fm.Start("powershell.exe", "-NoLogo -NoExit -Command Set-Location -LiteralPath '" + f.Act.Loc.Replace("'", "''") + "'", null, true), Here); A("nav.explorer", "탐색기로 열기", "", f => { if (f.Act.Grid.Current != null && !f.Act.Grid.Current.Up) Kit.Reveal(f.Act.Grid.Current.Path); else Kit.Open(f.Act.Loc); }, Here, null, "explorer");

            _cat = "창 · 탭";
            A("pane.switch", "반대쪽 창으로", "Tab", f => { if (!FmState.Dual) { FmState.Active = 1 - FmState.Active; f.ActiveChanged(); } f.Panes[FmState.Dual ? 1 - FmState.Active : FmState.Active].Grid.Focus(); }); A("pane.swap", "두 창 맞바꾸기", "Ctrl+U", f => { var t = FmState.Tabs[0].ToList(); FmState.Tabs[0].Clear(); FmState.Tabs[0].AddRange(FmState.Tabs[1]); FmState.Tabs[1].Clear(); FmState.Tabs[1].AddRange(t); int c = FmState.Cur[0]; FmState.Cur[0] = FmState.Cur[1]; FmState.Cur[1] = c; foreach (var p in f.Panes) p.Show_(false); FmState.Save(); });
            A("pane.same", "반대쪽도 이 폴더로", "Alt+O", f => f.Oth.Go(f.Act.Loc)); A("pane.dual", "두 창 · 한 창", "Ctrl+F12", f => { FmState.Dual = !FmState.Dual; f.Relayout(); }, null, f => FmState.Dual); A("pane.stack", "위아래로 나누기", "Alt+F12", f => { FmState.Stacked = !FmState.Stacked; f.Relayout(); }, null, f => FmState.Stacked);
            foreach (var p in new[] { 25, 50, 75 }) { int pp = p; A("pane.split" + p, "왼쪽 창 " + p + "%", "", f => { FmState.Split = pp / 100.0; f.Relayout(); }); } A("pane.places", "장소 보이기", "Ctrl+B", f => { FmState.Places = !FmState.Places; f.Rail.Visible = FmState.Places; f.Relayout(); }, null, f => FmState.Places);
            A("tab.new", "새 탭", "Ctrl+T", f => f.Act.NewTab(f.Act.Loc)); A("tab.dup", "이 탭을 반대쪽에도", "", f => f.Oth.NewTab(f.Act.Loc)); A("tab.close", "탭 닫기", "Ctrl+W", f => f.Act.CloseTab(f.Act.TabIndex_)); A("tab.reopen", "닫은 탭 다시 열기", "Ctrl+Shift+T", f => { var (s, t) = f.Closed.Pop(); var p = f.Panes[s]; p.Tabs.Add(t); p.SelectTab(p.Tabs.Count - 1); }, f => f.Closed.Count > 0); A("tab.closeothers", "다른 탭 모두 닫기", "", f => { var k = f.Act.Tab; f.Act.Tabs.RemoveAll(t => t != k && !t.Locked); FmState.Cur[f.Act.Side] = f.Act.Tabs.IndexOf(k); f.Act.Show_(true); FmState.Save(); });
            A("tab.lock", "탭 고정", "", f => { f.Act.Tab.Locked = !f.Act.Tab.Locked; f.Act.Paint_(); FmState.Save(); }, null, f => f.Act.Tab.Locked); A("tab.other", "탭을 반대쪽으로 옮기기", "", f => { var t = f.Act.Tab; f.Oth.Tabs.Add(t); int i = f.Act.TabIndex_; f.Act.Tabs.RemoveAt(i); FmState.Cur[f.Act.Side] = Math.Max(0, i - 1); f.Oth.SelectTab(f.Oth.Tabs.Count - 1, false); f.Act.Show_(false); }, f => f.Act.Tabs.Count > 1);
            A("tab.next", "다음 탭", "Ctrl+Tab", f => f.Act.SelectTab((f.Act.TabIndex_ + 1) % f.Act.Tabs.Count)); A("tab.prev", "이전 탭", "Ctrl+Shift+Tab", f => f.Act.SelectTab((f.Act.TabIndex_ + f.Act.Tabs.Count - 1) % f.Act.Tabs.Count)); A("tab.save", "탭 묶음 저장…", "", f => Settings_.SaveTabs(f)); A("tab.load", "탭 묶음 열기…", "", f => Settings_.LoadTabs(f));

            _cat = "보기";
            A("view.details", "자세히", "Ctrl+1", f => f.Act.SetView(GridView.Details), null, f => f.Act.Tab.View == GridView.Details); A("view.brief", "간단히", "Ctrl+2", f => f.Act.SetView(GridView.Brief), null, f => f.Act.Tab.View == GridView.Brief); A("view.thumbs", "미리보기 그림", "Ctrl+3", f => f.Act.SetView(GridView.Thumbs), null, f => f.Act.Tab.View == GridView.Thumbs); A("view.bigger", "그림 크게", "Ctrl+Oemplus", f => { FileGrid.Thumb += 32; f.Act.Grid.Apply(true); }, f => f.Act.Tab.View == GridView.Thumbs); A("view.smaller", "그림 작게", "Ctrl+OemMinus", f => { FileGrid.Thumb -= 32; f.Act.Grid.Apply(true); }, f => f.Act.Tab.View == GridView.Thumbs);
            foreach (var (id, t, k) in new[] { ("name", "이름순", "Ctrl+F3"), ("ext", "확장자순", "Ctrl+F4"), ("time", "날짜순", "Ctrl+F5"), ("size", "크기순", "Ctrl+F6") }) { var i = id; A("sort." + id, t, k, f => f.Act.Grid.SortOn(i), null, f => f.Act.Grid.SortBy == i); }
            A("view.hidden", "숨긴 파일 보이기", "Ctrl+H", f => { f.ShowHidden = !f.ShowHidden; foreach (var p in f.Panes) p.Reload(); }, null, f => f.ShowHidden); A("view.system", "시스템 파일 보이기", "", f => { f.ShowSystem = !f.ShowSystem; if (f.ShowSystem) f.ShowHidden = true; foreach (var p in f.Panes) p.Reload(); }, null, f => f.ShowSystem);
            A("view.filter", "목록 거르기", "Ctrl+F", f => f.Act.FilterOn(), null, null, "filter"); A("view.cols", "열 고르기", "", f => f.ColumnMenu(f.Act, new Point(T.Dpi(20), T.Dpi(20)))); A("view.dirsize", "폴더 크기 모두 재기", "Alt+Shift+Enter", f => f.Act.Measure(f.Act.Grid.Items), Here); A("view.preview", "미리보기 선반", "Ctrl+Q", f => f.ToggleDock(1), null, f => FmState.Dock == 1); A("view.log", "기록 선반", "", f => f.ToggleDock(2), null, f => FmState.Dock == 2, "log"); A("view.jobs", "작업 선반", "", f => f.ToggleDock(3), null, f => FmState.Dock == 3); A("view.cmd", "명령 줄로", "Ctrl+Shift+Enter", f => f.FocusCmd()); A("view.cmdname", "이름을 명령 줄에 넣기", "Ctrl+Shift+Insert", f => f.FocusCmd(string.Join(" ", T_(f).Select(v => Kit.Quote(v.Name))) + " "), Any);

            _cat = "고르기";
            A("sel.all", "모두 표시", "Ctrl+A", f => f.Act.Grid.Mark(v => true, true)); A("sel.none", "표시 모두 풀기", "Ctrl+Shift+A", f => f.Act.Grid.SetMarks(new VItem[0])); A("sel.invert", "표시 뒤집기", "Multiply", f => f.Act.Grid.Invert(true)); A("sel.files", "파일만 표시", "", f => f.Act.Grid.SetMarks(f.Act.Grid.Items.Where(v => !v.Dir))); A("sel.dirs", "폴더만 표시", "", f => f.Act.Grid.SetMarks(f.Act.Grid.Items.Where(v => v.Dir)));
            A("sel.add", "무늬로 표시…", "Add", f => Pat(f, true)); A("sel.sub", "무늬로 표시 풀기…", "Subtract", f => Pat(f, false)); A("sel.ext", "같은 확장자 표시", "Alt+Add", f => { var x = f.Act.Grid.Current.Ext; f.Act.Grid.Mark(v => !v.Dir && v.Ext == x, true); }, FileCur); A("sel.same", "이름이 같은 것 표시 (확장자 무시)", "", f => { var x = f.Act.Grid.Current.Base; f.Act.Grid.Mark(v => string.Equals(v.Base, x, StringComparison.OrdinalIgnoreCase), true); }, Any); A("sel.save", "표시 기억하기", "", f => _mem = new HashSet<string>(f.Act.Grid.Marked.Select(v => v.Name), StringComparer.OrdinalIgnoreCase)); A("sel.load", "기억한 표시 되살리기", "Divide", f => f.Act.Grid.Mark(v => _mem.Contains(v.Name), true), f => _mem.Count > 0); A("sel.clip", "클립보드의 이름으로 표시", "", f => { var h = new HashSet<string>(Clipboard.GetText().Replace("\r", "").Split('\n').Select(x => Vfs.Title(x.Trim().Trim('"'))), StringComparer.OrdinalIgnoreCase); f.Act.Grid.SetMarks(f.Act.Grid.Items.Where(v => h.Contains(v.Name))); });

            _cat = "파일";
            A("file.open", "열기", "", f => f.OpenItem(f.Act, f.Act.Grid.Current), f => f.Act.Grid.Current != null); A("file.openwith", "연결 프로그램…", "", f => Fm.Start("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + f.Act.Grid.Current.Path, null), f => Loc(f) && FileCur(f)); A("file.runadmin", "관리자로 실행", "", f => Fm.Start(f.Act.Grid.Current.Path, "", f.Act.Loc, true), f => Loc(f) && FileCur(f)); A("file.view", "보기", "F3", f => { var v = f.Act.Grid.Current; if (v.Dir) f.Act.Measure(new[] { v }); else f.Fetched(v, p => Viewer.Open(f.Host, p, f.Act.Grid.Items.Where(x => !x.Dir && Vfs.KindOf(x.Path) == Place.Local).Select(x => x.Path).ToList())); }, f => f.Act.Grid.Current != null && !f.Act.Grid.Current.Up && K(f) != Place.Registry && K(f) != Place.Home, null, "view"); A("file.edit", "고치기", "F4", f => { var v = f.Act.Grid.Current; if (K(f) == Place.Registry) { f.RegEdit(v); return; } Edit(f, v); }, FileCur, null, "edit");
            A("file.copy", "반대쪽으로 복사", "F5", f => FileDlg.Transfer(f, false), Any, null, "copy"); A("file.move", "반대쪽으로 이동", "F6", f => FileDlg.Transfer(f, true), Any, null, "move"); A("file.copynow", "묻지 않고 반대쪽으로 복사", "Ctrl+Shift+F5", f => Ops.Transfer(T_(f), f.Act.Loc, f.Oth.Loc, false), Any); A("file.dup", "여기에 복사본 만들기", "Shift+F5", f => FileDlg.Duplicate(f), Loc); A("file.rename", "이름 바꾸기", "F2", f => f.Act.Grid.BeginRename(), Any, null, "ren"); A("file.mkdir", "새 폴더", "F7", f => FileDlg.Mkdir(f), Wr, null, "md mkdir"); A("file.new", "새 파일", "Shift+F4", f => FileDlg.NewFile(f), Here, null, "new touch");
            A("file.delete", "지우기 (휴지통)", "Delete", f => FileDlg.Delete(f, false), Any, null, "del"); A("file.delete8", "지우기", "F8", f => FileDlg.Delete(f, false), Any); A("file.erase", "완전히 지우기", "Shift+Delete", f => FileDlg.Delete(f, true), Any); A("file.attr", "속성 · 시간 바꾸기…", "Ctrl+Shift+Z", f => FileDlg.Attr(f), Loc, null, "attr"); A("file.perm", "권한 · 소유자…", "", f => FileDlg.Perm(f), Loc); A("file.link", "링크 만들기…", "Ctrl+Shift+L", f => FileDlg.Link(f), Loc, null, "link"); A("file.split", "파일 나누기…", "", f => FileDlg.Split(f), f => Loc(f) && FileCur(f)); A("file.join", "나눈 파일 합치기…", "", f => FileDlg.JoinParts(f), LocFiles);
            A("file.shell", "Windows 메뉴…", "Shift+F10", f => ShellX.Menu(f, P(T_(f)), Cursor.Position), Loc); A("file.props", "Windows 속성", "Alt+Enter", f => ShellX.Properties(Loc(f) ? P(T_(f)).ToArray() : new[] { f.Act.Grid.Current != null && !f.Act.Grid.Current.Up ? f.Act.Grid.Current.Path : f.Act.Loc }, f.Host.Handle), f => Loc(f) || Here(f) || K(f) == Place.Home && f.Act.Grid.Current != null && Vfs.KindOf(f.Act.Grid.Current.Path) == Place.Local);

            _cat = "클립보드";
            A("clip.copy", "복사", "Ctrl+C", f => { ClipX.Put(T_(f), false); OpLog.Add(I18n.F("클립보드에 복사: {0}개", T_(f).Count)); }, Any); A("clip.cut", "잘라내기", "Ctrl+X", f => ClipX.Put(T_(f), true), Any); A("clip.paste", "붙여넣기", "Ctrl+V", f => { var (p, mv) = ClipX.Get(); if (p.Count > 0) { Ops.Transfer(ClipX.Items(p), Vfs.Parent(p[0]), f.Act.Loc, mv); if (mv) try { Clipboard.Clear(); } catch { } } else FileDlg.PasteData(f); }, Wr);
            A("clip.path", "전체 경로 복사", "Ctrl+Shift+C", f => Txt(T_(f).Count > 0 ? string.Join("\r\n", P(T_(f))) : f.Act.Loc)); A("clip.name", "이름만 복사", "", f => Txt(string.Join("\r\n", T_(f).Select(v => v.Name))), Any); A("clip.unc", "네트워크 경로(UNC)로 복사", "", f => Txt(string.Join("\r\n", P(T_(f)).Select(ShellX.Unc))), Loc); A("clip.list", "목록을 표로 복사", "", f => Txt(FileDlg.ListText(f, "\t")), f => K(f) != Place.Home); A("clip.listsave", "목록을 CSV 로 저장…", "", f => FileDlg.SaveText(f, "list.csv", FileDlg.ListText(f, ",")), f => K(f) != Place.Home);

            _cat = "찾기 · 비교";
            A("find.index", "{S} 로 이 폴더 안에서 바로 찾기", "Ctrl+Shift+F", f => { var l = f.Act.Loc; f.Host.SetMode(Modes.Search, "search"); f.Host.Search?.SetText(l.Length > 3 && Vfs.KindOf(l) == Place.Local ? "under:\"" + l + "\" " : "", true); }, null, null, "swiftsearch");
            A("find.open", "파일 찾기…", "Alt+F7", f => FindForm.Open(f, 0), null, null, "find"); A("find.dups", "같은 파일(중복) 찾기…", "", f => FindForm.Open(f, 1), null, null, "dup"); A("cmp.marks", "두 창 비교해서 표시", "Shift+F2", f => FileDlg.Compare(f), f => FmState.Dual); A("cmp.clear", "비교 색 지우기", "", f => { f.Marks[0] = f.Marks[1] = null; foreach (var p in f.Panes) p.Paint_(); }, f => f.Marks[0] != null); A("cmp.sync", "두 폴더 맞추기(동기화)…", "Ctrl+Shift+S", f => SyncForm.Open(f), f => FmState.Dual && Vfs.Writable(f.Panes[0].Loc) && Vfs.Writable(f.Panes[1].Loc), null, "sync");
            A("cmp.files", "두 파일 비교…", "Ctrl+Shift+D", f => { var t = Files(f); VItem a = t[0], b = t.Count > 1 ? t[1] : f.Oth.Grid.Items.FirstOrDefault(v => !v.Dir && v.Name == a.Name) ?? f.Oth.Grid.Targets().FirstOrDefault(v => !v.Dir); if (b == null) throw new IOException(I18n.T("비교할 다른 파일을 고르세요 (두 개 표시하거나 반대쪽 창에서 하나).")); f.Fetched(a, x => f.Fetched(b, y => CompareForm.Open(f.Host, x, y))); }, f => K(f) != Place.Home && Files(f).Count > 0, null, "diff");

            _cat = "이름 도구"; A("name.multi", "이름 여러 개 바꾸기…", "Ctrl+M", f => RenameForm.Open(f), Loc, null, "mren"); A("name.undo", "마지막 여러 개 이름 바꾸기 되돌리기", "", f => RenameForm.Undo(f), f => RenameForm.CanUndo);
            foreach (var q in NameTool.Quick) { var qq = q; A("name." + q.id, q.title, "", f => { var l = T_(f).Select(v => { var s = NameTool.Split(v.Name, v.Dir); return (v.Path, qq.f(s.b, s.e)); }).ToList(); RenameForm.Apply(f, l); }, Loc); }

            _cat = "압축"; A("arc.pack", "압축하기…", "Alt+F5", f => ArcDlg.Pack(f), Loc, null, "pack"); A("arc.unpack", "압축 풀기…", "Alt+F9", f => ArcDlg.Unpack(f), f => LocFiles(f) && Files(f).All(v => ZipNow.Archive.OpenExts.Contains("." + v.Ext)), null, "unpack"); A("arc.here", "여기에 바로 풀기", "", f => Ops.Unpack(P(Files(f)), f.Act.Loc, "smart", null), f => LocFiles(f) && Files(f).All(v => ZipNow.Archive.OpenExts.Contains("." + v.Ext))); A("arc.test", "압축 파일 검사", "Alt+Shift+F9", f => Ops.TestArchives(P(Files(f))), f => LocFiles(f) && Files(f).All(v => ZipNow.Archive.OpenExts.Contains("." + v.Ext))); A("arc.pw", "압축 비밀번호 입력…", "", f => { var file = Vfs.ArcFile(f.Act.Loc); var p = Dialogs.Input(f.Host, I18n.F("'{0}' 의 비밀번호", Path.GetFileName(file)), "", null, true); if (p != null) { Vfs.ArcPass[file] = p; f.Act.Reload(); } }, f => K(f) == Place.Archive);

            _cat = "체크섬"; A("sum.make", "체크섬 만들기…", "", f => SumForm.Make(f), Loc, null, "sum"); A("sum.verify", "체크섬 확인", "", f => SumForm.Verify(f, f.Act.Grid.Current.Path), f => Loc(f) && FileCur(f)); A("sum.show", "체크섬 바로 보기", "", f => SumForm.Show_(f), LocFiles);

            _cat = "글 도구"; A("text.tools", "글 파일 고치기 도구…", "", f => TextDlg.Open(f), LocFiles, null, "text"); A("text.count", "줄 · 낱말 · 글자 세기", "", f => TextDlg.Count(f), LocFiles); A("text.b64enc", "Base64 로 바꾸기", "", f => TextDlg.Base64(f, true), LocFiles); A("text.b64dec", "Base64 풀기", "", f => TextDlg.Base64(f, false), LocFiles); A("text.hex", "16진수로 보기", "", f => Viewer.Open(f.Host, f.Act.Grid.Current.Path, null, 1), f => Loc(f) && FileCur(f));
            _cat = "그림 · 소리"; bool pic(Fm f) => LocFiles(f) && Files(f).All(Pic.Is); bool aud(Fm f) => LocFiles(f) && Files(f).All(v => Fm.AudioExt.Contains(v.Ext)); A("pic.convert", "그림 바꾸기 (형식 · 크기 · 돌리기)…", "", f => MediaDlg.Convert(f), pic, null, "img"); A("pic.right", "오른쪽으로 90° 돌리기", "", f => MediaDlg.Rotate(f, 90), pic); A("pic.left", "왼쪽으로 90° 돌리기", "", f => MediaDlg.Rotate(f, 270), pic); A("pic.strip", "촬영 정보(EXIF · 위치) 지우기", "", f => MediaDlg.Strip(f), pic); A("pic.date", "찍은 날짜 도구…", "", f => MediaDlg.Dates(f), pic); A("pic.wall", "바탕 화면으로", "", f => ShellX.Wallpaper(f.Act.Grid.Current.Path), f => pic(f) && FileCur(f));
            A("media.play", "듣기 · 이어 듣기", "", f => Player.Play(f, P(Files(f))), aud, null, "play"); A("media.stop", "소리 멈추기", "", f => Player.Stop(), f => Player.On, null, "stop"); A("media.info", "상세 정보 보기", "", f => MediaDlg.Info(f), LocFiles); A("media.csv", "상세 정보를 CSV 로 저장…", "", f => MediaDlg.Csv(f), LocFiles); A("media.strip", "소리 파일 태그 지우기", "", f => MediaDlg.StripTags(f), f => aud(f) && Files(f).All(v => v.Ext == "mp3"));

            _cat = "모음 · 서버"; A("set.add", "모음에 넣기…", "Ctrl+Shift+B", f => FileDlg.ToSet(f)); A("set.remove", "모음에서 빼기 (파일은 그대로)", "", f => { var n = f.Act.Loc.Substring(4); Sets.Remove(n, P(T_(f))); Ops.Touch(f.Act.Loc); }, f => K(f) == Place.Set && Any(f)); A("net.add", "서버 추가…", "Ctrl+N", f => { if (NetDlg.Edit(f.Host, null)) f.Rail.Reload(); }, null, null, "server"); A("net.import", "ClientNow 서버 가져오기", "", f => NetDlg.Import(f)); A("net.off", "서버 연결 끊기", "", f => { var s = Vfs.NetSite(f.Act.Loc); f.Act.Go("pc:"); Net.Close(s); f.Rail.Reload(); }, f => K(f) == Place.Net); A("net.map", "네트워크 드라이브 연결…", "", f => Fm.Start("rundll32.exe", "shell32.dll,SHHelpShortcuts_RunDLL Connect", null)); A("net.unmap", "네트워크 드라이브 끊기…", "", f => Fm.Start("rundll32.exe", "shell32.dll,SHHelpShortcuts_RunDLL Disconnect", null));
            _cat = "레지스트리"; A("reg.new", "새 값 · 새 키…", "", f => f.RegNew(), f => K(f) == Place.Registry && f.Act.Loc != "reg:"); A("reg.export", "reg 파일로 내보내기…", "", f => { var c = f.Act.Grid.Current; var l = c != null && c.Dir && !c.Up ? c.Path : f.Act.Loc; var o = FileDlg.SaveAs(f, Vfs.Title(l) + ".reg"); if (o != null) { Reg.Export(l, o); OpLog.Add(I18n.F("저장: {0}", o)); } }, f => K(f) == Place.Registry && f.Act.Loc != "reg:");

            _cat = "Windows";
            foreach (var (id, t, file, arg) in new[] { ("control", "제어판", "control.exe", ""), ("settings", "Windows 설정", "ms-settings:", ""), ("apps", "앱 제거", "ms-settings:appsfeatures", ""), ("devmgmt", "장치 관리자", "devmgmt.msc", ""), ("diskmgmt", "디스크 관리", "diskmgmt.msc", ""), ("services", "서비스", "services.msc", ""), ("eventvwr", "이벤트 보기", "eventvwr.msc", ""), ("taskmgr", "작업 관리자", "taskmgr.exe", ""), ("taskschd", "작업 스케줄러", "taskschd.msc", ""), ("compmgmt", "컴퓨터 관리", "compmgmt.msc", ""), ("network", "네트워크 연결", "ncpa.cpl", ""), ("display", "디스플레이", "ms-settings:display", ""), ("sound", "소리", "mmsys.cpl", ""), ("power", "전원 옵션", "powercfg.cpl", ""), ("firewall", "방화벽", "firewall.cpl", ""), ("env", "환경 변수", "rundll32.exe", "sysdm.cpl,EditEnvironmentVariables"), ("system", "시스템 속성", "sysdm.cpl", ""), ("regedit", "레지스트리 편집기", "regedit.exe", ""), ("date", "날짜 · 시간", "timedate.cpl", ""), ("printers", "프린터", "ms-settings:printers", "") }) { string a1 = file, a2 = arg; A("win." + id, t, "", f => Fm.Start(a1, a2, null)); }
            A("win.trash", "휴지통 열기", "", f => Fm.Start("explorer.exe", "shell:RecycleBinFolder", null)); A("win.emptytrash", "휴지통 비우기…", "", f => ShellX.EmptyBin(f.Host.Handle)); A("win.lock", "화면 잠그기", "", f => Fm.Start("rundll32.exe", "user32.dll,LockWorkStation", null));
        }
        static HashSet<string> _mem = new HashSet<string>();
        static void Txt(string s) { if (s.Length > 0) { Clipboard.SetDataObject(s, true, 5, 60); OpLog.Add(I18n.T("클립보드에 복사했습니다")); } }
        static void Pat(Fm f, bool on) { var p = Dialogs.Input(f.Host, I18n.T(on ? "표시할 이름 무늬 (예: *.jpg;*.png · !*.tmp 는 빼기 · /정규식/)" : "표시를 풀 이름 무늬"), Kit.Get("fm.pat", "*.*")); if (string.IsNullOrEmpty(p)) return; Kit.Set("fm.pat", p); var m = Match.Compile(p == "*.*" ? "*" : p); f.Act.Grid.Mark(v => m(v.Name), on); }
        /// <summary>글 파일은 안의 편집기로, 설정에 편집기를 정했으면 그것으로</summary>
        static void Edit(Fm f, VItem v)
        {
            var ed = Kit.Get("fm.editor", ""); var k = Vfs.KindOf(v.Path);
            f.Fetched(v, p => { if (ed.Length > 0) { Fm.Start(ed, Kit.Quote(p), Path.GetDirectoryName(p)); return; } Editor.Open(f.Host, p, k == Place.Local ? (Action)null : () => { var up = new VItem { Name = v.Name, Path = p, Size = new FileInfo(p).Length, Time = DateTime.Now }; var spec = Prefs.Spec(OpKind.Copy, new List<string>(), ""); spec.Conflict = Conflict.Overwrite; Ops.Transfer(new[] { up }, Path.GetDirectoryName(p), Vfs.Parent(v.Path), false, spec); }); });
        }

        // ── 찾기 ──
        public static List<Cmd> Search(string q)
        {
            q = (q ?? "").Trim(); if (q.Length == 0) return All.ToList(); var w = q.ToLowerInvariant().Split(' ');
            return All.Select(c => { string t = I18n.T(c.Title).ToLowerInvariant(), all = t + " " + c.Title.ToLowerInvariant() + " " + I18n.T(c.Cat).ToLowerInvariant() + " " + c.Id + " " + (c.Alias ?? ""); if (!w.All(all.Contains)) return (c, s: -1); return (c, s: (t.StartsWith(q.ToLowerInvariant()) ? 4 : 0) + (w.All(t.Contains) ? 2 : 0) + (c.Alias != null && c.Alias.Split(' ').Contains(q.ToLowerInvariant()) ? 8 : 0)); }).Where(x => x.s >= 0).OrderByDescending(x => x.s).Select(x => x.c).ToList();
        }

        // ── 단축키 ("Ctrl+Shift+F5" 글로 저장, 바꾼 것만) ──
        public static Dictionary<string, string> Custom { get => (Kit.Get("fm.keys", "") ?? "").Split('\n').Where(x => x.Contains("=")).GroupBy(x => x.Substring(0, x.IndexOf('='))).ToDictionary(g => g.Key, g => g.Last().Substring(g.Key.Length + 1)); set { Kit.Set("fm.keys", value.Count == 0 ? null : string.Join("\n", value.Select(k => k.Key + "=" + k.Value))); _keys = null; } }
        static Dictionary<string, string> _cust; public static void KeysChanged() { _keys = null; _cust = null; }
        public static string KeyOf(string id) { var c = _cust ?? (_cust = Custom); return c.TryGetValue(id, out var k) ? k : Find(id)?.Key ?? ""; }
        public static string KeyText(string id) => Pretty(KeyOf(id));
        public static string Pretty(string k) => string.IsNullOrEmpty(k) ? "" : k.Replace("Oemplus", "=").Replace("OemMinus", "-").Replace("Multiply", "Num *").Replace("Subtract", "Num -").Replace("Divide", "Num /").Replace("Add", "Num +").Replace("Delete", "Del").Replace("Insert", "Ins").Replace("Left", "←").Replace("Right", "→").Replace("Up", "↑");
        public static Keys Parse(string s) { var r = Keys.None; if (string.IsNullOrEmpty(s)) return r; foreach (var p in s.Split('+')) { if (p == "Ctrl") r |= Keys.Control; else if (p == "Shift") r |= Keys.Shift; else if (p == "Alt") r |= Keys.Alt; else { var n = p.Length == 1 && char.IsDigit(p[0]) ? "D" + p : p == "Backspace" ? "Back" : p; if (Enum.TryParse(n, out Keys k)) r |= k; else return Keys.None; } } return r; }
        public static string Text(Keys k) { var c = k & Keys.KeyCode; if (c == Keys.None || c == Keys.ControlKey || c == Keys.ShiftKey || c == Keys.Menu) return ""; string n = c >= Keys.D0 && c <= Keys.D9 ? ((char)c).ToString() : c == Keys.Back ? "Backspace" : c == Keys.Return ? "Enter" : c == Keys.Prior ? "PageUp" : c == Keys.Next ? "PageDown" : c.ToString(); return ((k & Keys.Control) != 0 ? "Ctrl+" : "") + ((k & Keys.Alt) != 0 ? "Alt+" : "") + ((k & Keys.Shift) != 0 ? "Shift+" : "") + n; }
        public static string ByKey(Keys k)
        {
            if (_keys == null) { var d = new Dictionary<Keys, string>(); foreach (var c in All) { var x = Parse(KeyOf(c.Id)); if (x != Keys.None && !d.ContainsKey(x)) d[x] = c.Id; } var cu = Custom; foreach (var c in cu) { var x = Parse(c.Value); if (x != Keys.None && _by.ContainsKey(c.Key)) d[x] = c.Key; } foreach (var u in UserCmds.All) { var x = Parse(u.Key); if (x != Keys.None) d[x] = "user:" + u.Name; } _keys = d; }
            return _keys.TryGetValue(k, out var id) ? id : null;
        }
    }

    // ═══════════ 내 명령: 프로그램 · PowerShell · MapNow 명령 이어 하기 ═══════════
    public sealed class UserCmd { public string Name = "", Alias = "", Key = "", Body = "", Args = "", Dir = ""; public int Kind; public bool Menu, Admin, Each; }
    public static class UserCmds
    {
        static List<UserCmd> _all; static string F => Path.Combine(Kit.DataDir, "commands.json");
        public static List<UserCmd> All { get { if (_all == null) { _all = new List<UserCmd>(); try { if (File.Exists(F)) foreach (var o in MiniJson.Arr(MiniJson.Parse(File.ReadAllText(F, Encoding.UTF8))) ?? new List<object>()) _all.Add(new UserCmd { Name = MiniJson.Str(o, "name") ?? "", Alias = MiniJson.Str(o, "alias") ?? "", Key = MiniJson.Str(o, "key") ?? "", Body = MiniJson.Str(o, "body") ?? "", Args = MiniJson.Str(o, "args") ?? "", Dir = MiniJson.Str(o, "dir") ?? "", Kind = (int)MiniJson.Num(o, 0, "kind"), Menu = MiniJson.Bool(o, false, "menu"), Admin = MiniJson.Bool(o, false, "admin"), Each = MiniJson.Bool(o, false, "each") }); } catch (Exception ex) { Kit.Log("commands.json: " + ex.Message); } } return _all; } }
        public static void Reset() { _all = null; Cmds.KeysChanged(); }
        public static void Save() { File.WriteAllText(F, MiniJson.Write(All.Select(u => (object)MiniJson.O("name", u.Name, "alias", u.Alias, "key", u.Key, "body", u.Body, "args", u.Args, "dir", u.Dir, "kind", (double)u.Kind, "menu", u.Menu, "admin", u.Admin, "each", u.Each)).ToList()), new UTF8Encoding(false)); Cmds.KeysChanged(); }
        public const string Help = "{file} 고른 파일 · {files} 표시한 파일 모두 · {name} 이름 · {base} 확장자 뺀 이름 · {ext} 확장자 · {dir} 이 폴더 · {other} 반대쪽 폴더 · {list} 표시한 경로를 적은 임시 글 파일 · {ask:질문} 실행할 때 물어봄 · {args} 명령 줄에 덧붙인 글";
        static string Fill(Fm f, string s, VItem v, IList<VItem> all, string rest)
        {
            return System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\{(\w+)(?::([^}]*))?\}", m =>
            {
                switch (m.Groups[1].Value)
                {
                    case "file": return Kit.Quote(v?.Path ?? ""); case "files": return string.Join(" ", all.Select(x => Kit.Quote(x.Path))); case "name": return v?.Name ?? ""; case "base": return v?.Base ?? ""; case "ext": return v?.Ext ?? ""; case "dir": return f.Act.Loc.TrimEnd('\\'); case "other": return f.Oth.Loc.TrimEnd('\\'); case "args": return rest;
                    case "list": { Directory.CreateDirectory(Vfs.TempRoot); var p = Path.Combine(Vfs.TempRoot, "list-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt"); File.WriteAllLines(p, all.Select(x => x.Path), new UTF8Encoding(true)); return Kit.Quote(p); }
                    case "ask": { var a = Dialogs.Input(f.Host, m.Groups[2].Value.Length > 0 ? m.Groups[2].Value : I18n.T("값을 입력하세요")); if (a == null) throw new OperationCanceledException(); return a; }
                    default: return m.Value;
                }
            });
        }
        public static void Run(Fm f, UserCmd u, string rest)
        {
            var t = f.Act.Grid.Targets(); string dir = Vfs.KindOf(f.Act.Loc) == Place.Local ? f.Act.Loc : null; if (u.Dir.Length > 0) dir = Fill(f, u.Dir, t.FirstOrDefault(), t, rest).Trim('"'); OpLog.Add(I18n.F("내 명령: {0}", u.Name));
            if (u.Kind == 2) { foreach (var l in u.Body.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && x[0] != '#')) { if (Cmds.Find(l) != null) f.Run(l); else f.Exec(Fill(f, l, t.FirstOrDefault(), t, rest)); } return; }
            foreach (var v in u.Each && t.Count > 0 ? t : new List<VItem> { t.FirstOrDefault() })
            {
                var set = u.Each && v != null ? new List<VItem> { v } : t;
                if (u.Kind == 0) { Fm.Start(Environment.ExpandEnvironmentVariables(Fill(f, u.Body, v, set, rest)).Trim('"'), Fill(f, u.Args, v, set, rest), dir, u.Admin); continue; }
                // PowerShell: 경로를 글에 끼워 넣지 않고 변수로 넘김 ($File $Files $Dir $Other $Args_)
                string q(string s) => "'" + (s ?? "").Replace("'", "''") + "'"; var ps = "$File=" + q(v?.Path) + ";$Files=@(" + string.Join(",", set.Select(x => q(x.Path))) + ");$Dir=" + q(f.Act.Loc) + ";$Other=" + q(f.Oth.Loc) + ";$Args_=" + q(rest) + "\n" + u.Body;
                Fm.Start("powershell.exe", "-NoLogo -NoProfile -ExecutionPolicy Bypass " + (u.Args.Contains("-NoExit") ? "-NoExit " : "") + "-EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(ps)), dir, u.Admin);
            }
        }
    }

    // ═══════════ 명령 찾기 창 ═══════════
    static class Palette
    {
        sealed class Pop : Form { protected override bool ShowWithoutActivation => false; protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ClassStyle |= 0x20000; return c; } } }
        static void Show_(Fm f, string hint, Func<string, List<(string text, string sub, string right, bool dim, Action run)>> get)
        {
            var t = T.Cur; var p = new Pop { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, BackColor = t.Border, Padding = new Padding(1), KeyPreview = true, Font = t.Font }; int w = Math.Min(T.Dpi(620), f.Width - T.Dpi(40)), h = Math.Min(T.Dpi(460), f.Height - T.Dpi(60)); var o = f.PointToScreen(new Point((f.Width - w) / 2, T.Dpi(8))); p.SetBounds(o.X, o.Y, w, h);
            var top = new Panel { Dock = DockStyle.Top, Height = T.Fh(46), BackColor = t.Surface, Padding = new Padding(T.Dpi(10), T.Dpi(7), T.Dpi(10), T.Dpi(6)) }; var box = new TInput(300) { Dock = DockStyle.Fill }; top.Controls.Add(box); var list = new ListBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = t.Surface, ForeColor = t.Text, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = T.Fh(32), IntegralHeight = false }; var foot = new Label { Dock = DockStyle.Bottom, Height = T.Fh(24), BackColor = t.Surface2, ForeColor = t.SubText, Font = t.Small, Text = I18n.T(hint), TextAlign = ContentAlignment.MiddleCenter }; p.Controls.Add(list); p.Controls.Add(foot); p.Controls.Add(top);
            var rows = new List<(string text, string sub, string right, bool dim, Action run)>(); void Fill() { rows = get(box.Text); list.BeginUpdate(); list.Items.Clear(); foreach (var r in rows) list.Items.Add(r.text); if (rows.Count > 0) list.SelectedIndex = 0; list.EndUpdate(); }
            DarkBars.On(list); list.DrawItem += (s, e) => { if (e.Index < 0 || e.Index >= rows.Count) return; var r = rows[e.Index]; bool sel = (e.State & DrawItemState.Selected) != 0; using (var b = new SolidBrush(sel ? Kit.Mix(t.Surface, t.Accent, 0.22) : t.Surface)) e.Graphics.FillRectangle(b, e.Bounds); const TextFormatFlags F = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine; int rw = r.right.Length > 0 ? TextRenderer.MeasureText(r.right, t.Small).Width + T.Dpi(8) : 0; var b2 = e.Bounds; int sw = T.Dpi(110); TextRenderer.DrawText(e.Graphics, r.sub, t.Small, new Rectangle(b2.X + T.Dpi(12), b2.Y, sw, b2.Height), t.SubText, F); TextRenderer.DrawText(e.Graphics, r.text, t.Font, new Rectangle(b2.X + T.Dpi(12) + sw, b2.Y, b2.Width - sw - rw - T.Dpi(26), b2.Height), r.dim ? t.SubText : t.Text, F); if (rw > 0) TextRenderer.DrawText(e.Graphics, r.right, t.Small, new Rectangle(b2.Right - rw - T.Dpi(10), b2.Y, rw, b2.Height), t.SubText, F | TextFormatFlags.Right); };
            bool done = false; void Go() { if (done || list.SelectedIndex < 0) return; done = true; var a = rows[list.SelectedIndex].run; p.Close(); f.Act.Grid.Focus(); f.Post(a); } box.Box.TextChanged += (s, e) => Fill(); list.MouseClick += (s, e) => Go();
            p.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { p.Close(); e.Handled = true; } else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Go(); } else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up || e.KeyCode == Keys.PageDown || e.KeyCode == Keys.PageUp) { e.Handled = e.SuppressKeyPress = true; int n = rows.Count; if (n > 0) list.SelectedIndex = Math.Max(0, Math.Min(n - 1, list.SelectedIndex + (e.KeyCode == Keys.Down ? 1 : e.KeyCode == Keys.Up ? -1 : e.KeyCode == Keys.PageDown ? 10 : -10))); } };
            p.Deactivate += (s, e) => { if (!done && !p.IsDisposed) p.BeginInvoke(new Action(p.Close)); }; p.FormClosed += (s, e) => p.BeginInvoke(new Action(p.Dispose)); Fill(); p.Show(f.Host); box.Box.Focus();
        }
        public static void Open(Fm f) => Show_(f, "이름의 일부를 치고 Enter — 흐린 글자는 지금 쓸 수 없는 명령", q =>
        {
            var r = Cmds.Search(q).Select(c => { var cc = c; return (I18n.T(c.Title), I18n.T(c.Cat), Cmds.KeyText(c.Id), c.When != null && !c.When(f), (Action)(() => { var l = Used; l.Remove(cc.Id); l.Insert(0, cc.Id); Kit.Set("fm.used", string.Join("|", l.Take(12))); f.Run(cc.Id); })); }).ToList();
            var u = UserCmds.All.Where(x => q.Trim().Length == 0 || x.Name.IndexOf(q.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).Select(x => (x.Name, I18n.T("내 명령"), Cmds.Pretty(x.Key), false, (Action)(() => f.Safe(() => UserCmds.Run(f, x, ""))))); if (q.Trim().Length == 0) { var us = Used; r = Cmds.All.Where(c => us.Contains(c.Id)).OrderBy(c => us.IndexOf(c.Id)).Select(c => { var cc = c; return (I18n.T(c.Title), "🕘 " + I18n.T(c.Cat), Cmds.KeyText(c.Id), c.When != null && !c.When(f), (Action)(() => f.Run(cc.Id))); }).Concat(r).ToList(); } return u.Concat(r).ToList();
        });
        static List<string> Used => (Kit.Get("fm.used", "") ?? "").Split('|').Where(x => x.Length > 0).ToList();
        public static void Places(Fm f) => Show_(f, "최근에 간 곳과 즐겨찾기 — 이름의 일부를 치고 Enter", q => (Kit.Get("fm.recent", "") ?? "").Split('\n').Where(x => x.Length > 0).Select(x => (x, "최근")).Concat(Favs.All.Select(x => (Favs.Parse(x).loc, "즐겨찾기"))).Where(x => q.Trim().Length == 0 || x.Item1.IndexOf(q.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).Select(x => (Vfs.Title(x.Item1) + "   " + x.Item1, I18n.T(x.Item2), "", false, (Action)(() => f.Act.Go(x.Item1)))).ToList());
    }
}

// 파일 작업 대화 상자: 복사 · 이동 · 새 폴더 · 지우기 · 속성 · 권한 · 링크 · 나누기 · 압축 · 서버 · 레지스트리
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    /// <summary>도구 창의 틀: 위 = 조건, 가운데 = 결과, 아래 = 단추 · 상태</summary>
    class ToolForm : ThemedForm
    {
        protected readonly FlowLayoutPanel Top_, Btns; protected readonly Panel Mid; protected readonly Label Info; protected CancellationTokenSource Cts; protected readonly Fm F;
        public ToolForm(Fm f, string title, int w, int h)
        {
            F = f; T.DpiScale = T.FormScale(this); var t = T.Cur; Text = title; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(T.Dpi(w), T.Dpi(h)); MinimumSize = new Size(T.Dpi(480), T.Dpi(320)); try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { } KeyPreview = true;
            Top_ = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = t.Window, Padding = new Padding(T.Dpi(16), T.Dpi(10), T.Dpi(16), T.Dpi(8)) };
            var bot = new Panel { Dock = DockStyle.Bottom, Height = T.Fh(54), BackColor = t.Window, Padding = new Padding(T.Dpi(16), T.Dpi(9), T.Dpi(16), T.Dpi(9)) }; Btns = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, AutoSize = true, BackColor = t.Window }; Info = new Label { Dock = DockStyle.Fill, ForeColor = t.SubText, BackColor = t.Window, Font = t.Font, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false }; bot.Controls.Add(Info); bot.Controls.Add(Btns);
            Mid = new Panel { Dock = DockStyle.Fill, BackColor = t.Surface }; Controls.Add(Mid); Controls.Add(bot); Controls.Add(Top_); KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape && !e.Handled) { e.Handled = true; if (Cts != null && !Cts.IsCancellationRequested) Cts.Cancel(); else Close(); } }; FormClosed += (s, e) => { Cts?.Cancel(); };
        }
        protected TButton Btn(string text, BtnKind k, Action a) { var b = new TButton(text, k) { Margin = new Padding(T.Dpi(6), 0, 0, 0) }; b.Click += (s, e) => Try(a); Btns.Controls.Add(b); return b; }
        protected void Try(Action a) { try { a(); } catch (OperationCanceledException) { } catch (Exception ex) { var x = ex is AggregateException g ? g.GetBaseException() : ex; Kit.Log(Text + ": " + x); Dialogs.Error(this, x.Message); } }
        protected void Ui(Action a) { if (IsDisposed || !IsHandleCreated) return; try { BeginInvoke(a); } catch { } }
        /// <summary>뒤에서 하고 화면에 돌려줌. 하는 중에는 Esc 로 멈춤</summary>
        protected async void Work(Action<CancellationToken> work, Action done) { if (Cts != null) return; var c = Cts = new CancellationTokenSource(); Exception er = null; await Task.Run(() => { try { work(c.Token); } catch (OperationCanceledException) { } catch (Exception ex) { er = ex; } }); bool cancel = c.IsCancellationRequested; Cts = null; if (IsDisposed) return; if (er != null) { Info.Text = er.Message; Kit.Log(Text + ": " + er); } Try(done); if (cancel) Info.Text = I18n.T("멈췄습니다") + "  ·  " + Info.Text; }
        public static Label Lb(string s) { var l = L.Text(s, true); l.Margin = new Padding(0, T.Dpi(8), T.Dpi(8), 0); return l; }
        protected void Row(params Control[] c) { var r = L.Row(c); r.Margin = new Padding(0, 0, 0, T.Dpi(6)); Top_.Controls.Add(r); }
    }

    static class FileDlg
    {
        static string Names(IList<VItem> t) => t.Count == 1 ? t[0].Name : I18n.F("{0}개 항목", t.Count);
        public static string SaveAs(Fm f, string name) { using (var d = new SaveFileDialog { FileName = name, InitialDirectory = Vfs.KindOf(f.Act.Loc) == Place.Local ? f.Act.Loc : "", Filter = "*" + Path.GetExtension(name) + "|*" + Path.GetExtension(name) + "|*.*|*.*" }) return d.ShowDialog(f.Host) == DialogResult.OK ? d.FileName : null; }
        public static void SaveText(Fm f, string name, string text) { var p = SaveAs(f, name); if (p == null) return; File.WriteAllText(p, text, new UTF8Encoding(true)); OpLog.Add(I18n.F("저장: {0}", p)); }

        public static void Transfer(Fm f, bool move)
        {
            var t = f.Act.Grid.Targets(); string from = f.Act.Loc, to = f.Oth.Loc; if (t.Count == 0) return; TInput box = null; TCombo cf = null; TCheck vf = null, acl = null; TInput ex = null;
            int r = Dialogs.Custom(f.Host, move ? "이동" : "복사", I18n.F(move ? "{0} 을(를) 여기로 이동합니다." : "{0} 을(를) 여기로 복사합니다.", Names(t)), new[] { move ? "이동" : "복사", "취소" }, b =>
            {
                box = new TInput(540); box.Text = to == "pc:" ? "" : to; b.Body.Controls.Add(box); b.Body.Controls.Add(L.Text(I18n.T("같은 이름이 있으면"), true)); cf = new TCombo(420, Prefs.ConflictNames.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = (int)Prefs.Conflict }; b.Body.Controls.Add(cf);
                b.Body.Controls.Add(L.Text(I18n.T("빼고 복사할 이름 (예: *.tmp;node_modules)"), true)); ex = new TInput(420); b.Body.Controls.Add(ex); vf = new TCheck("다 쓴 뒤 검증 (디스크에서 다시 읽어 해시 비교)") { Checked = Prefs.Verify, Margin = new Padding(0, T.Dpi(8), 0, 0) }; b.Body.Controls.Add(vf); acl = new TCheck("권한(ACL)도 함께") { Checked = Prefs.Acl }; b.Body.Controls.Add(acl);
                box.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; b.Result = 0; b.Close(); } }; b.Shown += (s, e) => { box.Box.Focus(); box.Box.SelectAll(); };
            }, 610);
            if (r != 0) return; var dest = Vfs.Normalize(box.Text.Trim(), from); if (box.Text.Trim().Length == 0) return; if (Vfs.KindOf(dest) == Place.Local && !Directory.Exists(dest)) { if (!Dialogs.Confirm(f.Host, I18n.F("폴더가 없습니다. 만들까요?\n\n{0}", dest), "만들기")) return; Directory.CreateDirectory(dest); }
            if (Vfs.KindOf(dest) == Place.Local && t.Any(i => i.Dir && Vfs.KindOf(i.Path) == Place.Local && (dest.TrimEnd('\\') + "\\").StartsWith(i.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) throw new IOException(I18n.F("폴더를 그 안으로 복사 · 이동할 수 없습니다: {0}", t[0].Name));
            if (string.Equals(dest.TrimEnd('\\', '/'), from.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) { if (move) return; Duplicate(f); return; }
            var spec = Prefs.Spec(move ? OpKind.Move : OpKind.Copy, new List<string>(), dest); spec.Conflict = (Conflict)Math.Max(0, cf.SelectedIndex); spec.Verify = vf.Checked; spec.Acl = acl.Checked; spec.Exclude = ex.Text.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).ToList(); if (Vfs.KindOf(dest) == Place.Local) Prefs.AddRecent(dest); Ops.Transfer(t, from, dest, move, spec); f.Act.Grid.SetMarks(new VItem[0]);
        }
        public static void Duplicate(Fm f) { var spec = Prefs.Spec(OpKind.Copy, new List<string>(), f.Act.Loc); spec.Conflict = Conflict.Rename; Ops.Transfer(f.Act.Grid.Targets(), f.Act.Loc, f.Act.Loc, false, spec); }
        public static void Mkdir(Fm f)
        {
            TInput b1 = null; if (Dialogs.Custom(f.Host, "새 폴더", "여러 단계는 \\ 로, 여러 개는 ; 로 나눠 한 번에 만들 수 있습니다.", new[] { "만들기", "취소" }, b => { b1 = new TInput(460); b1.Text = f.Act.Grid.Current is VItem c && !c.Up ? c.Base : ""; b.Body.Controls.Add(b1); b1.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; b.Result = 0; b.Close(); } }; b.Shown += (s, e) => { b1.Box.Focus(); b1.Box.SelectAll(); }; }, 540) != 0) return;
            string first = null; foreach (var n in b1.Text.Split(';').Select(x => x.Trim().Trim('\\', '/')).Where(x => x.Length > 0)) { if (Vfs.KindOf(f.Act.Loc) == Place.Local) { foreach (var part in n.Split('\\', '/')) { var bad = NameTool.Bad(part); if (bad != null) throw new IOException(I18n.T(bad) + ": " + part); } if (Directory.Exists(Path.Combine(f.Act.Loc, n))) throw new IOException(I18n.F("이미 있음: {0}", n)); } Ops.Mkdir(f.Act.Loc, n.Replace('/', '\\')); first = first ?? n.Split('\\', '/')[0]; }
            if (first != null) { f.Act.Go(f.Act.Loc, first, false); Ops.Touch(f.Oth.Loc == f.Act.Loc ? f.Act.Loc : null); }
        }
        public static void NewFile(Fm f)
        {
            var n = Dialogs.Input(f.Host, "새 파일 이름", "새 파일.txt", "새 파일"); if (string.IsNullOrWhiteSpace(n)) return; n = n.Trim(); var bad = NameTool.Bad(n); if (bad != null) throw new IOException(I18n.T(bad) + ": " + n); var p = Path.Combine(f.Act.Loc, n); if (Native.Exists(p)) throw new IOException(I18n.F("이미 있음: {0}", n)); File.WriteAllBytes(p, new byte[0]); UndoLog.Made(p); OpLog.Add(I18n.F("새 파일: {0}", p)); f.Act.Go(f.Act.Loc, n, false); if (Fm.TextExt.Contains(VItem.ExtOf(n))) f.Post(() => Editor.Open(f.Host, p, null));
        }
        public static void Delete(Fm f, bool perm)
        {
            var t = f.Act.Grid.Targets(); if (t.Count == 0) return; if (Vfs.KindOf(f.Act.Loc) == Place.Set && !perm) { int c = Dialogs.Choose(f.Host, I18n.F("{0} — 모음에서만 뺄까요, 파일을 지울까요?", Names(t)), "모음에서 빼기", "파일을 휴지통으로", "취소"); if (c == 0) { f.Run("set.remove"); return; } if (c != 1) return; }
            bool lst = Vfs.KindOf(f.Act.Loc) == Place.Recent || Vfs.KindOf(f.Act.Loc) == Place.Lib; bool bin = !perm && t.All(v => Vfs.KindOf(v.Path) == Place.Local && Bin.Has(v.Path)); bool none = !perm && !bin && t.All(v => Vfs.KindOf(v.Path) == Place.Local); if (!bin || lst || Kit.GetBool("fm.askdel", true)) { string list = string.Join("\n", t.Take(8).Select(v => "· " + v.Name)) + (t.Count > 8 ? "\n…" : ""); if (!Dialogs.Confirm(f.Host, I18n.F(bin ? "{0} 을(를) 휴지통으로 보낼까요?" : "{0} 을(를) 완전히 지울까요? 되돌릴 수 없습니다.", Names(t)) + (none ? "\n" + I18n.T("이곳에는 휴지통이 없습니다 (네트워크 · USB, 또는 휴지통을 꺼 둔 드라이브).") : "") + (lst ? "\n" + I18n.T("목록에서 빼는 것이 아니라 파일 자체를 지웁니다.") : "") + (t.Count > 1 ? "\n\n" + list : ""), bin ? "휴지통으로" : "완전히 지우기", "취소", !bin)) return; }
            int i = f.Act.Grid.CursorIndex; var gone = new HashSet<VItem>(t); f.Act.Tab.Cursor = f.Act.Grid.Items.Skip(i).FirstOrDefault(v => !gone.Contains(v))?.Name ?? f.Act.Grid.Items.Take(Math.Max(0, i)).LastOrDefault(v => !gone.Contains(v))?.Name; if (f.Act.Tab.Cursor != null) f.Act.Grid.GoTo(f.Act.Tab.Cursor); Ops.Delete(t, f.Act.Loc, !bin);
        }
        /// <summary>파일이 아닌 클립보드: 그림은 PNG, 글은 TXT 로</summary>
        public static void PasteData(Fm f)
        {
            if (Vfs.KindOf(f.Act.Loc) != Place.Local) return; if (Clipboard.ContainsImage()) { var n = Dialogs.Input(f.Host, "클립보드의 그림을 파일로 저장합니다.", DateTime.Now.ToString("yyyy-MM-dd HHmmss") + ".png", "붙여넣기"); if (string.IsNullOrWhiteSpace(n)) return; if (!n.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) n += ".png"; using (var im = Clipboard.GetImage()) using (var fs = new FileStream(Path.Combine(f.Act.Loc, n), FileMode.CreateNew)) im.Save(fs, System.Drawing.Imaging.ImageFormat.Png); UndoLog.Made(Path.Combine(f.Act.Loc, n)); f.Act.Go(f.Act.Loc, n, false); }
            else if (Clipboard.ContainsText()) { var n = Dialogs.Input(f.Host, "클립보드의 글을 파일로 저장합니다.", DateTime.Now.ToString("yyyy-MM-dd HHmmss") + ".txt", "붙여넣기"); if (string.IsNullOrWhiteSpace(n)) return; using (var fs = new FileStream(Path.Combine(f.Act.Loc, n), FileMode.CreateNew)) using (var w = new StreamWriter(fs, new UTF8Encoding(false))) w.Write(Clipboard.GetText()); UndoLog.Made(Path.Combine(f.Act.Loc, n)); f.Act.Go(f.Act.Loc, n, false); }
        }
        public static string ListText(Fm f, string sep)
        {
            var cols = f.Act.Grid.Cols.Select(c => c.col).ToList(); var it = f.Act.Grid.Marked.Count > 0 ? f.Act.Grid.Targets() : f.Act.Grid.Items.Where(v => !v.Up).ToList(); string cell(string s) => sep == "," ? Media.Csv(new[] { s }) : (s ?? "").Replace('\t', ' ');
            return string.Join("\r\n", new[] { string.Join(sep, cols.Select(c => cell(I18n.T(c.Title)))) }.Concat(it.Select(v => string.Join(sep, cols.Select(c => cell(c.Id == "size" && v.Size >= 0 ? v.Size.ToString() : c.Text(v))))))) + "\r\n";
        }

        public static void Attr(Fm f)
        {
            var t = f.Act.Grid.Targets(); var names = new[] { ("읽기 전용", 1u), ("숨김", 2u), ("시스템", 4u), ("보관", 0x20u), ("색인 안 함", 0x2000u) }; var seg = new TSegment[5]; TInput[] tm = new TInput[3]; TCheck sub = null; string[] tn = { "만든 시간", "바뀐 시간", "연 시간" }; var one = t.Count == 1 ? t[0] : null; DateTime?[] val = new DateTime?[3];
            if (Dialogs.Custom(f.Host, "속성 · 시간 바꾸기", Names(t), new[] { "바꾸기", "취소" }, b =>
            {
                for (int i = 0; i < 5; i++) { int n = t.Count(v => (v.Attr & names[i].Item2) != 0); seg[i] = new TSegment("그대로", "켜기", "끄기"); var lb = L.Text(I18n.T(names[i].Item1) + (n == 0 ? "" : n == t.Count ? "  ✔" : "  (" + n + ")")); lb.AutoSize = false; lb.Size = new Size(T.Dpi(150), T.Fh(24)); b.Body.Controls.Add(L.Row(lb, seg[i])); }
                b.Body.Controls.Add(L.Text(I18n.T("시간 — 비워 두면 그대로 (예: 2026-01-31 14:00 · now)"), true)); for (int i = 0; i < 3; i++) { tm[i] = new TInput(240); var lb = L.Text(I18n.T(tn[i])); lb.AutoSize = false; lb.Size = new Size(T.Dpi(150), T.Fh(24)); b.Body.Controls.Add(L.Row(lb, tm[i])); }
                if (t.Any(v => v.Dir)) { sub = new TCheck("폴더 안의 모든 것에도"); b.Body.Controls.Add(sub); }
                b.CanClose = r => { if (r != 0) return true; for (int i = 0; i < 3; i++) { var s = tm[i].Text.Trim(); val[i] = null; if (s.Length == 0) continue; if (s == "now") val[i] = DateTime.Now; else if (DateTime.TryParse(s, out var d)) val[i] = d; else { Dialogs.Error(b, I18n.F("날짜를 읽지 못했습니다: {0}", s)); return false; } } return true; };
            }) != 0) return;
            uint on = 0, off = 0; for (int i = 0; i < 5; i++) if (seg[i].SelectedIndex == 1) on |= names[i].Item2; else if (seg[i].SelectedIndex == 2) off |= names[i].Item2; if (on == 0 && off == 0 && val.All(v => v == null)) return; bool all = sub?.Checked == true; var ps = t.Select(v => v.Path).ToList(); string loc = f.Act.Loc;
            Task.Run(() => { var errs = new List<string>(); int n = Links.Set(ps, on, off, val[0], val[1], val[2], all, errs); OpLog.Add(I18n.F("속성 바꾸기: {0}개", n) + (errs.Count > 0 ? " · " + I18n.F("실패 {0}: {1}", errs.Count, errs[0]) : ""), errs.Count > 0); Ops.Touch(loc); });
        }
        public static void Perm(Fm f)
        {
            var t = f.Act.Grid.Targets(); var (ow, acl) = Links.Acl(t[0].Path); TCheck sub = null; string me = Environment.UserDomainName + "\\" + Environment.UserName; TInput who = null; int r = Dialogs.Custom(f.Host, "권한 · 소유자", t[0].Path + (t.Count > 1 ? "  +" + (t.Count - 1) : "") + "\n\n" + I18n.F("소유자: {0}", ow), new[] { "닫기", "내가 소유하기", "모든 권한 주기", "권한 초기화" }, b =>
            {
                var l = new TList { Width = T.Dpi(620), Height = T.Dpi(220) }; l.Col("누구", 280).Col("권한", 130).Col("종류", 90).Col("물려받음", 90); l.SetRows(acl.Select(a => new TRow(a, a.who, I18n.T(a.rights), I18n.T(a.deny ? "거부" : "허용"), a.inherited ? "✔" : "") { Fore = a.deny ? T.Cur.Danger : (Color?)null })); b.Body.Controls.Add(l); who = new TInput(320); who.Text = me; b.Body.Controls.Add(L.Row(L.Text(I18n.T("사용자 · 그룹")), who)); sub = new TCheck("폴더 안의 모든 것에도") { Checked = true }; b.Body.Controls.Add(sub); b.Body.Controls.Add(L.Text(I18n.T("바꿀 때는 관리자 확인(UAC)이 한 번 뜹니다."), true));
            }, 690); if (r < 1) return; if (!Dialogs.Confirm(f.Host, I18n.F("{0} 의 권한을 정말 바꿀까요? Windows 폴더나 프로그램 폴더라면 바꾸지 않는 편이 안전합니다.", Names(t)), "바꾸기", "취소", true)) return; var paths = t.Select(v => v.Path).ToList(); bool s2 = sub.Checked; string u = who.Text.Trim(); if (u.IndexOf('"') >= 0) return;
            Task.Run(() => { var o = Links.Permission(r == 1 ? "own" : r == 2 ? "grant" : "reset", r == 2 ? u + ":" + (t[0].Dir ? "(OI)(CI)F" : "F") : u, s2, paths); OpLog.Add(I18n.T("권한 바꾸기") + " — " + o, !o.Contains("OK")); });
        }
        public static void Link(Fm f)
        {
            var t = f.Act.Grid.Targets(); TSegment k = null; TInput dir = null, name = null; if (Dialogs.Custom(f.Host, "링크 만들기", Names(t), new[] { "만들기", "취소" }, b =>
            {
                k = new TSegment("바로 가기", "하드 링크", "심볼릭 링크", "정션"); if (t[0].Dir) k.SelectedIndex = 3; b.Body.Controls.Add(k); b.Body.Controls.Add(L.Text(I18n.T("만들 폴더"), true)); dir = new TInput(500); dir.Text = Vfs.KindOf(f.Oth.Loc) == Place.Local ? f.Oth.Loc : f.Act.Loc; b.Body.Controls.Add(dir); if (t.Count == 1) { b.Body.Controls.Add(L.Text(I18n.T("링크 이름"), true)); name = new TInput(500); name.Text = t[0].Name; b.Body.Controls.Add(name); }
                b.Body.Controls.Add(L.Text(I18n.T("하드 링크: 같은 드라이브의 파일 · 심볼릭: 어디든(관리자 확인이 필요할 수 있음) · 정션: 폴더"), true));
            }, 580) != 0) return; var er = new List<string>(); var made = new List<string>(); foreach (var v in t) { var at = Path.Combine(dir.Text.Trim(), name != null ? name.Text.Trim() : v.Name); var e = Links.Create(k.SelectedIndex, at, v.Path); if (e == null) made.Add(Native.Exists(at) ? at : at + ".lnk"); if (e != null) er.Add(v.Name + ": " + e); else OpLog.Add(I18n.F("링크: {0} → {1}", Path.Combine(dir.Text.Trim(), v.Name), v.Path)); } made.RemoveAll(m => !Native.Exists(m)); if (made.Count > 0) UndoLog.Made(made.ToArray()); Ops.Touch(dir.Text.Trim()); if (er.Count > 0) throw new IOException(string.Join("\n", er.Take(8)));
        }
        public static void Split(Fm f)
        {
            var v = f.Act.Grid.Current; TCombo c = null; TInput n = null, d = null; string[] sz = { "10", "100", "700", "1024", "2047", "4095" }; if (Dialogs.Custom(f.Host, "파일 나누기", v.Name + " · " + Kit.Size(v.Size), new[] { "나누기", "취소" }, b => { c = new TCombo(200, sz.Select(x => (object)(x + " MB")).Concat(new object[] { I18n.T("직접 입력") }).ToArray()) { SelectedIndex = 1 }; n = new TInput(120); n.Text = "100"; c.SelectedIndexChanged += (s, e) => { if (c.SelectedIndex < sz.Length) n.Text = sz[c.SelectedIndex]; }; b.Body.Controls.Add(L.Row(c, n, L.Text("MB"))); b.Body.Controls.Add(L.Text(I18n.T("만들 폴더"), true)); d = new TInput(460); d.Text = Vfs.KindOf(f.Oth.Loc) == Place.Local ? f.Oth.Loc : f.Act.Loc; b.Body.Controls.Add(d); }) != 0) return;
            if (!double.TryParse(n.Text, out var mb) || mb <= 0) throw new IOException(I18n.T("크기를 숫자로 적으세요.")); long part = (long)(mb * 1048576); string dest = d.Text.Trim(); Directory.CreateDirectory(dest); if (v.Size / part > 998) throw new IOException(I18n.T("조각이 999개를 넘습니다. 크기를 키우세요."));
            Ops.Run(I18n.T("파일 나누기") + " · " + v.Name, new[] { v.Path }, dest, job => { job.TotalBytes = v.Size; var buf = new byte[1 << 20]; using (var i = File.OpenRead(v.Path)) for (int k = 1; i.Position < i.Length || k == 1; k++) { string p = Path.Combine(dest, v.Name + "." + k.ToString("000")); using (var o = new FileStream(p, FileMode.CreateNew)) { long left = part; int g; while (left > 0 && (g = i.Read(buf, 0, (int)Math.Min(buf.Length, left))) > 0) { job.Cts.Token.ThrowIfCancellationRequested(); o.Write(buf, 0, g); left -= g; Interlocked.Add(ref job.DoneBytes, g); } } job.DoneFiles++; } job.TotalFiles = job.DoneFiles; }, dest);
        }
        public static void JoinParts(Fm f)
        {
            var v = f.Act.Grid.Current; var m = System.Text.RegularExpressions.Regex.Match(v.Name, @"^(.*)\.(\d{3})$"); var parts = f.Act.Grid.Marked.Count > 1 ? f.Act.Grid.Targets().Where(x => !x.Dir).OrderBy(x => x.Name, NameOrder.I).ToList() : m.Success ? f.Act.Grid.AllItems.Where(x => !x.Dir && System.Text.RegularExpressions.Regex.IsMatch(x.Name, "^" + System.Text.RegularExpressions.Regex.Escape(m.Groups[1].Value) + @"\.\d{3}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).OrderBy(x => x.Name, NameOrder.I).ToList() : null;
            if (parts == null || parts.Count < 2) throw new IOException(I18n.T("합칠 파일을 두 개 이상 표시하거나, 이름.001 조각 위에서 쓰세요.")); var n = Dialogs.Input(f.Host, I18n.F("{0}개 조각을 이 순서로 합칩니다: {1}", parts.Count, string.Join(", ", parts.Take(4).Select(x => x.Name)) + (parts.Count > 4 ? " …" : "")), m.Success ? m.Groups[1].Value : v.Base + "-joined." + v.Ext, "나눈 파일 합치기"); if (string.IsNullOrWhiteSpace(n)) return; string o = Path.Combine(f.Act.Loc, n.Trim());
            Ops.Run(I18n.T("파일 합치기") + " · " + n, parts.Select(x => x.Path), f.Act.Loc, job => { job.TotalBytes = parts.Sum(x => x.Size); string tmp = o + ".mapnow~"; if (File.Exists(o)) throw new IOException(I18n.F("이미 있음: {0}", o)); try { using (var w = File.Create(tmp)) { var buf = new byte[1 << 20]; foreach (var p in parts) using (var i = File.OpenRead(p.Path)) { int g; while ((g = i.Read(buf, 0, buf.Length)) > 0) { job.Cts.Token.ThrowIfCancellationRequested(); w.Write(buf, 0, g); Interlocked.Add(ref job.DoneBytes, g); } job.DoneFiles++; } } File.Move(tmp, o); } catch { File.Delete(tmp); throw; } job.TotalFiles = job.DoneFiles; }, f.Act.Loc);
        }
        /// <summary>두 창에서 다른 것만 표시 + 색</summary>
        public static void Compare(Fm f)
        {
            int w = Dialogs.Pick(f.Host, "무엇으로 비교할까요?", new[] { "이름 · 크기 · 날짜", "내용까지 (느림)" }, 0, "두 창 비교"); if (w < 0) return; List<DiffItem> d = null; string a = f.Panes[0].Loc, b = f.Panes[1].Loc; Exception er = null; Dialogs.Progress(f.Host, I18n.T("비교하는 중"), (pr, ct) => Task.Run(() => { try { d = FolderDiff.Compare(a, b, false, w == 1, "", s => pr(-1, s.Length > 0 ? s : a), ct); } catch (Exception ex) { er = ex; } })); if (er != null && !(er is OperationCanceledException)) throw er; if (d == null) return; var t = T.Cur; int diff = 0;
            for (int s = 0; s < 2; s++) { var c = new Dictionary<string, Color>(); foreach (var x in d) { var v = s == 0 ? x.L : x.R; if (v == null) continue; if (x.Kind != DiffKind.Same) c[v.Path] = x.Kind == DiffKind.LeftOnly || x.Kind == DiffKind.RightOnly ? t.Accent : x.Kind == DiffKind.Different ? t.Danger : (x.Kind == DiffKind.LeftNewer) == (s == 0) ? t.Good : t.Warn; } f.Marks[s] = c; var set = new HashSet<string>(d.Where(x => x.Kind != DiffKind.Same && (s == 0 ? x.L != null && x.Kind != DiffKind.RightNewer : x.R != null && x.Kind != DiffKind.LeftNewer)).Select(x => (s == 0 ? x.L : x.R).Path)); f.Panes[s].Grid.Tint = f.TintFor(f.Panes[s]); f.Panes[s].Grid.SetMarks(f.Panes[s].Grid.Items.Where(v => set.Contains(v.Path))); }
            diff = d.Count(x => x.Kind != DiffKind.Same); OpLog.Add(I18n.F("두 창 비교: 같음 {0} · 다름 {1}", d.Count - diff, diff)); Dialogs.Info(f.Host, diff == 0 ? I18n.T("두 폴더의 파일이 모두 같습니다. (하위 폴더는 '맞추기'로)") : I18n.F("다른 항목 {0}개를 표시했습니다. 파랑 = 한쪽에만 · 초록 = 더 새것 · 노랑 = 더 옛것 · 빨강 = 내용이 다름", diff));
        }
        public static void ToSet(Fm f) { var t = f.Act.Grid.Targets(); var n = Sets.Names(); string name = null; if (n.Count > 0) { int i = Dialogs.Pick(f.Host, I18n.F("{0} 을(를) 어느 모음에 넣을까요?", Names(t)), n.Concat(new[] { I18n.T("＋ 새 모음") }).ToList(), 0, "모음에 넣기"); if (i < 0) return; if (i < n.Count) name = n[i]; } name = name ?? Dialogs.Input(f.Host, "새 모음 이름 — 여러 폴더의 파일을 한 목록에 모아 둡니다 (파일은 옮기지 않음).", "", "모음"); if (string.IsNullOrWhiteSpace(name)) return; Sets.Add(name.Trim(), Vfs.KindOf(f.Act.Loc) == Place.Home ? new string[0] : t.Select(v => v.Path)); f.Rail.Reload(); Ops.Touch("set:" + name.Trim()); }
    }

    static class ArcDlg
    {
        public static void Pack(Fm f)
        {
            var t = f.Act.Grid.Targets(); string dir = Vfs.KindOf(f.Oth.Loc) == Place.Local && FmState.Dual ? f.Oth.Loc : f.Act.Loc, nm = t.Count == 1 ? t[0].Base : Vfs.Title(f.Act.Loc).Replace(":", "").Trim('\\'); var ex = new[] { "zip", "tar.gz", "tar" }; TInput o = null, pw = null, xc = null; TSegment fm = null; TSlider lv = null; TCheck each = null; string bad = Path.GetInvalidFileNameChars().Aggregate(nm, (a, c) => a.Replace(c, '_')); if (Dialogs.Custom(f.Host, "압축하기", t.Count == 1 ? t[0].Name : I18n.F("{0}개 항목", t.Count), new[] { "압축하기", "취소" }, b =>
            {
                o = new TInput(540); o.Text = Path.Combine(dir, bad + ".zip"); b.Body.Controls.Add(o); fm = new TSegment(ex); fm.SelectedIndexChanged += (s, e) => { var p = o.Text; foreach (var x in new[] { ".tar.gz", ".zip", ".tar" }) if (p.EndsWith(x, StringComparison.OrdinalIgnoreCase)) { p = p.Substring(0, p.Length - x.Length); break; } o.Text = p + "." + ex[fm.SelectedIndex]; }; b.Body.Controls.Add(fm);
                lv = new TSlider(0, 9, 260) { Value = 5, Format = v => v == 0 ? I18n.T("묶기만") : v + "" }; b.Body.Controls.Add(L.Row(L.Text(I18n.T("압축 세기")), lv)); pw = new TInput(260); pw.Box.UseSystemPasswordChar = true; b.Body.Controls.Add(L.Row(L.Text(I18n.T("비밀번호 (zip · AES-256, 비우면 없음)")), pw)); xc = new TInput(320); b.Body.Controls.Add(L.Row(L.Text(I18n.T("빼기")), xc)); if (t.Count > 1) { each = new TCheck("항목마다 따로 압축"); b.Body.Controls.Add(each); } b.Shown += (s, e) => { o.Box.Focus(); o.Box.Select(Path.GetDirectoryName(o.Text).TrimEnd('\\').Length + 1, bad.Length); };
            }, 610) != 0) return; string pass = pw.Text; if (pass.Length > 0 && !o.Text.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) throw new IOException(I18n.T("비밀번호는 zip 에서만 쓸 수 있습니다."));
            if (each?.Checked == true) { foreach (var v in t) One(new[] { v }, Path.Combine(Path.GetDirectoryName(o.Text), v.Base + "." + ex[fm.SelectedIndex])); } else One(t, o.Text.Trim()); void One(IList<VItem> it, string to) { if (File.Exists(to) && !Dialogs.Confirm(f.Host, I18n.F("이미 있습니다. 덮어쓸까요?\n\n{0}", to), "덮어쓰기", "취소", true)) return; Ops.Pack(it, f.Act.Loc, to, lv.Value, pass, xc.Text); }
        }
        public static void Unpack(Fm f)
        {
            var t = f.Act.Grid.Targets().Where(v => !v.Dir).Select(v => v.Path).ToList(); TInput o = null, pw = null; TSegment m = null; if (Dialogs.Custom(f.Host, "압축 풀기", t.Count == 1 ? Path.GetFileName(t[0]) : I18n.F("{0}개", t.Count), new[] { "풀기", "취소" }, b => { o = new TInput(540); o.Text = Vfs.KindOf(f.Oth.Loc) == Place.Local && FmState.Dual ? f.Oth.Loc : f.Act.Loc; b.Body.Controls.Add(o); m = new TSegment("알아서", "여기에 바로", "이름 폴더에"); b.Body.Controls.Add(m); pw = new TInput(260); pw.Box.UseSystemPasswordChar = true; b.Body.Controls.Add(L.Row(L.Text(I18n.T("비밀번호 (있으면)")), pw)); b.Body.Controls.Add(L.Text(I18n.T("알아서 = 안에 여러 개가 흩어져 있으면 새 폴더를 만들어 풉니다. 같은 이름이 있으면 '설정 → 기본값'을 따릅니다."), true)); }, 610) != 0) return; Directory.CreateDirectory(o.Text.Trim()); Ops.Unpack(t, o.Text.Trim(), new[] { "smart", "here", "folder" }[m.SelectedIndex], pw.Text);
        }
    }

    static class NetDlg
    {
        public static bool Edit(IWin32Window owner, ClientNow.Site old)
        {
            var s = old?.Clone() ?? new ClientNow.Site(); TCombo pr = null; TInput nm = null, ho = null, us = null, pw = null, pa = null, kf = null; TNumber po = null; TCheck sv = null; Label st = null; ClientNow.Site made = null; string msg = null; Control R(string l, params Control[] c) { var lb = L.Text(I18n.T(l)); lb.AutoSize = false; lb.Size = new Size(T.Dpi(120), T.Fh(24)); var r = L.Row(new Control[] { lb }.Concat(c).ToArray()); r.Margin = new Padding(0, 0, 0, T.Dpi(5)); return r; }
            ClientNow.Site Get() { var x = s.Clone(); x.Proto = ClientNow.Site.Protos[pr.SelectedIndex]; x.Host = ho.Text.Trim(); x.User = us.Text.Trim(); x.Port = (int)po.Value; x.Path = pa.Text.Trim(); x.KeyFile = kf.Text.Trim(); x.Name = (nm.Text.Trim().Length > 0 ? nm.Text.Trim() : x.Host).Replace("|", " "); x.SavePass = sv.Checked; if (pw.Text != "\u0001") x.Password = pw.Text; return x; }
            int rr = Dialogs.Custom(owner, old == null ? "서버 추가" : "서버 고치기", "", new[] { "저장", "취소" }, b =>
            {
                pr = new TCombo(220, ClientNow.Site.Protos.Select(x => (object)ClientNow.Site.ProtoLabel(x)).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(ClientNow.Site.Protos, s.Proto)) }; nm = new TInput(320); nm.Text = s.Name; ho = new TInput(320); ho.Text = s.Host; us = new TInput(320); us.Text = s.User; pw = new TInput(320); pw.Box.UseSystemPasswordChar = true; pw.Text = old != null && old.PassEnc.Length > 0 ? "\u0001" : ""; pa = new TInput(320); pa.Text = s.Path; kf = new TInput(320); kf.Text = s.KeyFile; po = new TNumber(0, 65535, 110) { Value = s.Port }; sv = new TCheck("비밀번호 저장 (이 Windows 사용자만 풀 수 있게 암호화)") { Checked = s.SavePass };
                b.Body.Controls.Add(R("이름", nm)); b.Body.Controls.Add(R("방식", pr)); b.Body.Controls.Add(R("주소", ho)); b.Body.Controls.Add(R("포트", po, L.Text(I18n.T("0 = 기본"), true))); b.Body.Controls.Add(R("사용자", us)); b.Body.Controls.Add(R("비밀번호", pw)); b.Body.Controls.Add(R("시작 폴더", pa)); var krow = R("SSH 키 파일", kf); b.Body.Controls.Add(krow); void K() => krow.Visible = ClientNow.Site.Protos[pr.SelectedIndex] == "sftp"; pr.SelectedIndexChanged += (a, e) => K(); K(); b.Body.Controls.Add(sv);
                st = L.Text(I18n.T("FTP 는 비밀번호와 파일이 암호화되지 않습니다. 될 수 있으면 SFTP · FTPS 를 쓰세요."), true, 480); var test = new TButton("연결 시험"); test.Click += async (a, e) => { var x = Get(); test.Enabled = false; st.Text = I18n.T("연결하는 중…"); var er = await Task.Run(() => { try { using (var c = ClientNow.Remotes.Connect(x, x.Password)) c.List(x.Path.Length > 0 ? x.Path : "/"); return null; } catch (Exception ex) { return ClientNow.Remotes.Friendly(ex); } }); if (b.IsDisposed) return; test.Enabled = true; st.Text = er ?? "✔ " + I18n.T("연결됩니다"); }; b.Body.Controls.Add(test); b.Body.Controls.Add(st);
                ho.Box.Leave += (a, e) => { if (ho.Text.Contains("://")) { var p = ClientNow.Site.Parse(ho.Text.Trim()); if (p != null) { pr.SelectedIndex = Math.Max(0, Array.IndexOf(ClientNow.Site.Protos, p.Proto)); if (p.User.Length > 0) us.Text = p.User; if (p.Port > 0) po.Value = p.Port; if (p.Path.Length > 0) pa.Text = p.Path; ho.Text = p.Host; } } };
                b.CanClose = i => { if (i != 0) return true; made = Get(); msg = made.Host.Length == 0 ? "주소를 적으세요." : ClientNow.Sites.All.Any(x => (old == null || x.Name != old.Name) && string.Equals(x.Name, made.Name, StringComparison.OrdinalIgnoreCase)) ? "같은 이름의 서버가 이미 있습니다." : null; if (msg != null) Dialogs.Error(b, msg); return msg == null; };
            }, 560); if (rr != 0 || made == null) return false; if (old != null) { Net.Close(old.Name); int i = ClientNow.Sites.All.FindIndex(x => x.Name == old.Name); if (i >= 0) ClientNow.Sites.All[i] = made; else ClientNow.Sites.All.Add(made); } else ClientNow.Sites.All.Add(made); ClientNow.Sites.Save(); return true;
        }
        /// <summary>같은 PC · 사용자의 ClientNow 서버 목록 (암호화 방식이 같아 비밀번호도 그대로)</summary>
        public static void Import(Fm f)
        {
            var c = new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NAMU.LABS", "ClientNow", "sites.json"), Path.Combine(Path.GetDirectoryName(Kit.DataDir), "ClientNow", "sites.json") }.FirstOrDefault(File.Exists); if (c == null) using (var d = new OpenFileDialog { Filter = "sites.json|sites.json" }) { if (d.ShowDialog(f.Host) != DialogResult.OK) return; c = d.FileName; } int n = 0;
            foreach (var o in MiniJson.Arr(MiniJson.Parse(File.ReadAllText(c, Encoding.UTF8))) ?? new List<object>()) { var s = new ClientNow.Site { Name = MiniJson.Str(o, "name") ?? "", Proto = MiniJson.Str(o, "proto") ?? "sftp", Host = MiniJson.Str(o, "host") ?? "", User = MiniJson.Str(o, "user") ?? "", Path = MiniJson.Str(o, "path") ?? "", Port = (int)MiniJson.Num(o, 0, "port"), PassEnc = MiniJson.Str(o, "pass") ?? "", SavePass = MiniJson.Bool(o, true, "savePass"), Link = MiniJson.Bool(o, false, "link"), KeyFile = MiniJson.Str(o, "key") ?? "" }; if (s.Name.Length == 0 || ClientNow.Sites.Find(s.Name) != null || Array.IndexOf(ClientNow.Site.Protos, s.Proto) < 0) continue; ClientNow.Sites.All.Add(s); n++; } ClientNow.Sites.Save(); f.Rail.Reload(); Dialogs.Info(f.Host, I18n.F("서버 {0}개를 가져왔습니다.", n));
        }
    }

    public sealed partial class Fm
    {
        static readonly RegistryValueKind[] RK = { RegistryValueKind.String, RegistryValueKind.ExpandString, RegistryValueKind.MultiString, RegistryValueKind.DWord, RegistryValueKind.QWord, RegistryValueKind.Binary };
        public void RegEdit(VItem v)
        {
            if (v.Dir || v.Tag == null) return; var (name, kind) = ((string, RegistryValueKind))v.Tag; string loc = Vfs.Parent(v.Path); object cur; using (var k = Reg.Open(loc, false, out _)) cur = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames); string text = cur is string[] a ? string.Join("\r\n", a) : cur is byte[] b0 ? string.Join(" ", b0.Select(x => x.ToString("x2"))) : cur is int i ? unchecked((uint)i).ToString() : cur is long l ? unchecked((ulong)l).ToString() : Convert.ToString(cur); RegBox(loc, name, kind, text, false);
        }
        void RegBox(string loc, string name, RegistryValueKind kind, string text, bool add)
        {
            TInput n = null; TCombo kc = null; TextBox tb = null; object val = null; var t = T.Cur; if (Dialogs.Custom(Host, add ? "새 값" : "값 고치기", loc.Substring(4), new[] { "저장", "취소" }, b => { n = new TInput(420); n.Text = name; n.Enabled = add; b.Body.Controls.Add(L.Row(L.Text(I18n.T("이름")), n)); kc = new TCombo(220, RK.Select(x => (object)Reg.KindName(x)).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(RK, kind)), Enabled = add }; b.Body.Controls.Add(L.Row(L.Text(I18n.T("형식")), kc)); tb = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Width = T.Dpi(560), Height = T.Dpi(150), Text = text, BackColor = t.Input, ForeColor = t.InputText, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", T.Pt(t.FontSize)) }; DarkBars.On(tb); b.Body.Controls.Add(tb); b.Body.Controls.Add(L.Text(I18n.T("숫자는 10진 또는 0x16진 · 이진은 16진 바이트 · 여러 줄은 줄바꿈으로"), true)); b.CanClose = r => { if (r != 0) return true; try { val = Reg.Parse(tb.Text, RK[kc.SelectedIndex]); return true; } catch (Exception ex) { Dialogs.Error(b, ex.Message); return false; } }; }, 640) != 0) return;
            Safe(() => { using (var k = Reg.Open(loc, true, out _) ?? throw new IOException(I18n.T("쓸 수 없는 키입니다 (관리자 권한이 필요할 수 있습니다)."))) k.SetValue(n.Text, val, RK[kc.SelectedIndex]); OpLog.Add(I18n.F("레지스트리 값: {0}\\{1}", loc.Substring(4), n.Text)); Act.Reload(); });
        }
        public void RegNew() { int k = Dialogs.Choose(Host, "무엇을 만들까요?", "새 값", "새 키(폴더)", "취소"); if (k == 0) RegBox(Act.Loc, "", RegistryValueKind.String, "", true); else if (k == 1) { var n = Dialogs.Input(Host, "새 키 이름"); if (!string.IsNullOrWhiteSpace(n)) { Ops.Mkdir(Act.Loc, n.Trim()); Act.Reload(); } } }
    }
}

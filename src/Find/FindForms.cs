// SwiftSearch 의 작은 창들: 색인할 드라이브 · 제외 · 서비스 / 단축키 / 모드 고르기 / 찾기 말 도움말 / Everything 설정 가져오기
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow.Find
{
    /// <summary>설정 화면과 창이 함께 쓰는 카드들</summary>
    static class FindCards
    {
        const string SvcText = "켜면 (관리자 확인 한 번): NTFS 드라이브의 이름표를 바로 읽어 몇 초 만에 모든 파일을 색인합니다. 내 권한으로 열 수 없는 폴더의 이름도 찾을 수 있습니다.\n끄면: 폴더를 하나씩 훑습니다. 처음 한 번은 몇십 초에서 몇 분 걸리고, 열 수 없는 폴더는 나오지 않습니다. 그 뒤 바뀐 것은 똑같이 바로 반영됩니다.\n\n서비스는 읽기만 하고, 이 PC 의 관리자에게만 답합니다 (다른 사용자가 감춘 파일 이름이 새지 않게). 앱을 지우면 함께 지워집니다.";
        public static TCard Drives(IWin32Window o, Action re)
        {
            var c = new TCard("색인할 드라이브", "켜 둔 드라이브의 파일 · 폴더 이름을 찾을 수 있게 모아 둡니다"); var h = Hub.Start(); var list = new List<(DriveInfoRow r, Label l)>(); string St(DriveInfoRow r) => !r.On ? I18n.T("끔") : r.State == VolState.Reading ? I18n.F("읽는 중… {0}개", r.Items.ToString("N0")) : r.State == VolState.Ready ? I18n.F("{0}개", r.Items.ToString("N0")) + " · " + I18n.T(r.How == "service" ? "서비스로 읽음" : r.How == "raw" ? "관리자 권한으로 읽음" : "폴더를 훑음") + (r.Note.Length > 0 ? " · " + I18n.T(r.Note) : "") : r.State == VolState.Error ? "⚠ " + r.Note : I18n.T("기다리는 중");
            foreach (var r in h.Rows()) { var x = r; var k = new TCheck(r.Path + (r.Label.Length > 0 ? "  " + r.Label : "") + (r.Fs.Length > 0 ? "  ·  " + r.Fs : "") + (r.Network ? "  ·  " + I18n.T("네트워크") : r.Removable ? "  ·  " + I18n.T("이동식") : "")) { Checked = r.On }; var l = L.Text(St(r), true, 420); k.CheckedChanged += (s, e) => { h.SetDrive(x, k.Checked); }; list.Add((r, l)); KitForm.Full(c, L.Row(k, l)); }
            Action up = () => { try { if (c.IsHandleCreated && !c.IsDisposed) c.BeginInvoke(new Action(() => { foreach (var (r, l) in list) { var n = h.Rows().FirstOrDefault(q => q.Path == r.Path); if (n != null) l.Text = St(n); } })); } catch { } }; h.StateChanged += up; c.Disposed += (s, e) => h.StateChanged -= up;
            foreach (var p in Hub.Extra) { var x = p; var del = new TButton("빼기", BtnKind.Ghost); del.Click += (s, e) => { Hub.Extra = Hub.Extra.Where(q => q != x).ToList(); h.Wake(); re?.Invoke(); }; KitForm.Full(c, L.Row(L.Text("📁 " + p, false, 520), del)); }
            var add = new TButton("폴더 더하기…", BtnKind.Normal, "\uE710"); add.Click += (s, e) => { var p = FolderPicker.Pick(o, "색인에 더할 폴더 (네트워크 폴더도 됨)", null); if (p == null) return; Hub.Extra = Hub.Extra.Concat(new[] { p }).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); h.Wake(); re?.Invoke(); }; var again = new TButton("모두 다시 읽기", BtnKind.Normal, "\uE72C"); again.Click += (s, e) => h.Rescan(); KitForm.Full(c, L.Row(add, again)); KitForm.Full(c, KitForm.Sub("USB · SD 카드는 지켜보지 않고 꽂을 때와 새로 고칠 때 읽습니다 (지켜보는 동안에는 안전하게 꺼낼 수 없어서). 바뀐 것이 안 보이면 '모두 다시 읽기' 를 누르세요.")); return c;
        }
        public static TCard Service(IWin32Window o, Action re)
        {
            var c = new TCard("색인 서비스", "모든 폴더를 몇 초 만에 — 켤 때 관리자 확인을 한 번 묻습니다"); bool on = ServiceSetup.Installed; var st = L.Text("", false, 560); st.Text = I18n.T(!on ? "꺼짐 — 폴더를 훑어 색인합니다" : !ServiceSetup.Running ? "설치돼 있지만 멈춰 있습니다" : SvcClient.Taken ? "켜져 있지만 다른 프로그램이 통로 이름을 쓰고 있어 묻지 않습니다. PC 를 다시 시작해 보세요" : SvcClient.Old ? "옛 판이라 쓰지 않고 있습니다 — '새 판으로 바꾸기' 를 눌러 주세요" : !Admins.Me ? "켜짐 — 관리자에게만 답하므로 이 계정에서는 폴더를 훑습니다" : ServiceSetup.Current ? "켜짐" : "켜짐 — 앱에 든 새 판으로 바꿀 수 있습니다"); var go = new TButton(on ? "서비스 지우기" : "서비스 켜기…", on ? BtnKind.Normal : BtnKind.Primary, on ? null : "\uE7EF") { Enabled = ServiceSetup.Available || on }; var upd = new TButton(ServiceSetup.Running ? "새 판으로 바꾸기" : "다시 켜기", BtnKind.Primary) { Visible = on && (!ServiceSetup.Running || !ServiceSetup.Current) };
            void Do(string what) { if (what == "install" && !Dialogs.Confirm(o, I18n.T(SvcText), "켜기", "취소", false, I18n.T("색인 서비스"))) return; if (what == "install" && ServiceSetup.Shared() && !Dialogs.Confirm(o, I18n.F("이 앱이 있는 폴더는 이 PC 의 다른 Windows 사용자도 바꿀 수 있습니다.\n\n{0}\n\n이 PC 를 혼자 쓰면 괜찮습니다. 여럿이 쓰면 취소하고, 설치 프로그램으로 C: 드라이브에 설치한 뒤 켜 주세요. 누가 앱을 바꿔 두었다면 관리자 권한으로 돌게 됩니다.", Kit.ExeDir), "그래도 켜기", "취소")) return; go.Enabled = upd.Enabled = false; Task.Run(() => ServiceSetup.Elevate(what)).ContinueWith(t => { try { c.BeginInvoke(new Action(() => { int r = t.IsFaulted ? ServiceSetup.ScmFail : t.Result; if (r != ServiceSetup.Ok) Dialogs.Info(o, ServiceSetup.Why(r)); else Hub.I?.ServiceChanged(); re?.Invoke(); })); } catch { } }); }
            go.Click += (s, e) => Do(on ? "remove" : "install"); upd.Click += (s, e) => Do("install"); KitForm.Row(c, "지금", st); KitForm.Full(c, L.Row(go, upd)); KitForm.Full(c, KitForm.Sub(SvcText)); if (Kit.Portable) KitForm.Full(c, KitForm.Sub("포터블 판을 지울 때는 먼저 여기서 서비스를 지워 주세요.")); return c;
        }
        public static TCard Exclude_(IWin32Window o)
        {
            var c = new TCard("찾지 않을 것"); var x = Search.Ex; var f = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.FixedSingle, BackColor = T.Cur.Input, ForeColor = T.Cur.InputText, Font = T.Cur.Font, Width = T.Dpi(420), Height = T.Fh(84), Text = string.Join("\r\n", x.Folders) }; DarkBars.On(f); var add = new TButton("폴더 고르기…"); add.Click += (s, e) => { var p = FolderPicker.Pick(o, "찾지 않을 폴더", null); if (p != null) f.Text = (f.Text.Trim() + "\r\n" + p).Trim(); }; var fi = new TInput(420) { Text = x.Files }; var on = new TInput(420) { Text = x.Only }; var h = new TCheck("숨긴 파일 · 폴더") { Checked = x.Hidden }; var sy = new TCheck("시스템 파일 · 폴더") { Checked = x.System };
            var tm = new Timer { Interval = 700 }; tm.Tick += (s, e) => { tm.Stop(); Hub.SaveExclude(new Exclude { Folders = f.Text.Replace("\r", "").Split('\n').Select(p => p.Trim().TrimEnd('\\')).Where(p => p.Length > 1).ToList(), Files = fi.Text.Trim(), Only = on.Text.Trim(), Hidden = h.Checked, System = sy.Checked }); }; c.Disposed += (s, e) => { if (tm.Enabled) { tm.Stop(); } tm.Dispose(); }; void Later(object s, EventArgs e) { tm.Stop(); tm.Start(); } f.TextChanged += Later; fi.Box.TextChanged += Later; on.Box.TextChanged += Later; h.CheckedChanged += Later; sy.CheckedChanged += Later;
            KitForm.Row(c, "폴더 (한 줄에 하나)", L.Stack(f, L.Row(add))); KitForm.Row(c, "파일 (예: *.tmp;*.lnk)", fi); KitForm.Row(c, "이 파일만 (비우면 모두)", on); KitForm.Full(c, h); KitForm.Full(c, sy); return c;
        }
        public static TCard Hot(IWin32Window o, Action re)
        {
            var c = new TCard("찾기 단축키", "어디서든 누르면 바로 찾기"); var key = new HotBox { Value = Hotkey.Key }; var st = L.Text("", true, 620); void Say() { var h = Host.Cur; string k = Hotkey.Key; st.ForeColor = h?.HotFailed == true ? T.Cur.Danger : T.Cur.SubText; st.Text = k.Length == 0 ? I18n.T("꺼짐") : h?.HotFailed == true ? I18n.F("{0} 은(는) 다른 프로그램이 이미 쓰고 있어 쓸 수 없습니다. 다른 키를 골라 주세요.", k) : I18n.F("{0} 을(를) 누르면 뜹니다. 창을 닫아도 뒤에서 기다립니다.", k); }
            var on = new TCheck("단축키로 찾기") { Checked = Hotkey.Key.Length > 0 }; bool Use(string k) { string was = Hotkey.Key; var tk = Hotkey.Taken(k); if (k.Length > 0 && tk != null && !Dialogs.Confirm(o, I18n.F("{0} 은(는) 보통 '{1}' 이(가) 쓰는 키입니다. 그래도 쓸까요?", k, I18n.T(tk)), "쓰기", "취소")) return false; if (k.Length > 0 && Host.Cur != null && k != was && !Hotkey.Free(Host.Cur.Handle, k)) { Dialogs.Info(o, I18n.F("{0} 은(는) 다른 프로그램이 이미 쓰고 있어 쓸 수 없습니다. 다른 키를 골라 주세요.", k)); return false; } Hotkey.Key = k; Host.Cur?.ApplyHotkey(true); Say(); return true; }
            on.CheckedChanged += (s, e) => { if (on.Checked == Hotkey.Key.Length > 0) return; if (!on.Checked) { Use(""); key.Value = ""; } else { var k = Hotkey.Ideas.FirstOrDefault(x => Host.Cur == null || Hotkey.Free(Host.Cur.Handle, x)) ?? Hotkey.Default; if (Use(k)) key.Value = k; else on.Checked = false; } }; key.Changed += () => { if (key.Value.Length > 0 && Use(key.Value)) on.Checked = true; else key.Value = Hotkey.Key; };
            var idea = new TButton("추천 키", BtnKind.Ghost); idea.Click += (s, e) => { var m = new ContextMenuStrip { Renderer = new TMenuRenderer() }; foreach (var i in Hotkey.Ideas) { var x = i; bool ok = Host.Cur == null || Hotkey.Free(Host.Cur.Handle, i); m.Items.Add(new ToolStripMenuItem(i + (ok ? "" : "  — " + I18n.T("쓰는 중")), null, (a, b) => { if (Use(x)) { key.Value = x; on.Checked = true; } }) { Enabled = ok }); } m.Show(idea, new Point(0, idea.Height)); };
            var a1 = new PicCard("창", "큰 창이 뜹니다. 목록을 길게 보고 정렬 · 미리보기까지.", (g, r, t) => PicCard.HotPicture(g, r, false, t)) { On = Hotkey.Form_ != "bar" }; var a2 = new PicCard("막대", "화면 위쪽에 한 줄이 뜹니다. 파일 · 프로그램을 열고 셈도 합니다.", (g, r, t) => PicCard.HotPicture(g, r, true, t)) { On = Hotkey.Form_ == "bar" }; a1.Click += (s, e) => { Hotkey.Form_ = "window"; a1.On = true; a2.On = false; }; a2.Click += (s, e) => { Hotkey.Form_ = "bar"; a2.On = true; a1.On = false; };
            var b1 = PicCard.Look(false); var b2 = PicCard.Look(true); b1.On = !Looks.B; b2.On = Looks.B; b1.Click += (s, e) => { b1.On = true; b2.On = false; Looks.Pick(false); }; b2.Click += (s, e) => { b2.On = true; b1.On = false; Looks.Pick(true); };
            var game = new TCheck("전체 화면 게임을 하는 동안에는 쉬기") { Checked = Hotkey.NoGame }; game.CheckedChanged += (s, e) => { Hotkey.NoGame = game.Checked; Host.Cur?.ApplyHotkey(true); }; var tr = new TButton("지금 띄워 보기"); tr.Click += (s, e) => Host.Cur?.HotPressed(Hotkey.Form_); var hold = new TCheck("창을 열 때 찾던 말 비우기") { Checked = Kit.GetBool("find.clear", false) }; hold.CheckedChanged += (s, e) => Kit.Set("find.clear", hold.Checked); var cl = new TCheck("파일을 열면 찾기 창 숨기기") { Checked = Kit.GetBool("find.closeonopen", true) }; cl.CheckedChanged += (s, e) => Kit.Set("find.closeonopen", cl.Checked);
            KitForm.Full(c, on); KitForm.Row(c, "키", L.Row(key, idea)); KitForm.Full(c, st); KitForm.Full(c, PicCard.Flow(c, a1, a2)); KitForm.Full(c, L.Text(I18n.T("모양 — 막대와 찾기 창에 함께 쓰입니다 (B 는 막대에 가장 잘 맞습니다)"), false, 620)); KitForm.Full(c, PicCard.Flow(c, b1, b2)); KitForm.Full(c, game); KitForm.Full(c, hold); KitForm.Full(c, cl); KitForm.Full(c, L.Row(tr)); Say(); return c;
        }
        public static TCard Everything(IWin32Window o, Action re)
        {
            var c = new TCard("Everything 에서 옮겨 오기", "제외 폴더 · 거르개 · 즐겨찾기 · 단축키를 읽어 옵니다. Everything 의 파일은 읽기만 하고 바꾸지 않습니다"); var b = new TButton("읽어 오기…"); b.Click += (s, e) => { try { var r = EverythingImport.Run(o, null); if (r != null) { Dialogs.Info(o, r); re?.Invoke(); } } catch (Exception ex) { Dialogs.Error(o, ex.Message); } }; KitForm.Full(c, L.Row(b)); return c;
        }
        public static TCard Misc()
        {
            var c = new TCard("찾기"); var h = new TCheck("찾은 말과 연 횟수 기억하기 (이 PC 에만, 자주 연 것을 위로)") { Checked = RunLog.Keep }; h.CheckedChanged += (s, e) => RunLog.Keep = h.Checked; var by = new TSegment(I18n.T("Windows 탐색기"), Modes.Command.Name) { SelectedIndex = Kit.Get("find.folderby", "explorer") == "command" ? 1 : 0 }; by.SelectedIndexChanged += (s, e) => Kit.Set("find.folderby", by.SelectedIndex == 1 ? "command" : "explorer"); KitForm.Row(c, "'폴더 열기' 는", by); KitForm.Full(c, h); return c;
        }
    }

    /// <summary>단축키를 눌러서 적는 칸</summary>
    sealed class HotBox : TInput
    {
        string _v = ""; bool _win; public event Action Changed; public string Value { get => _v; set { _v = value ?? ""; Box.Text = _v.Length > 0 ? _v : I18n.T("여기를 누르고 키를 누르세요"); } } [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
        public HotBox() : base(230) { Box.ReadOnly = true; Box.BackColor = T.Cur.Input; Box.ForeColor = T.Cur.InputText; Box.AccessibleName = I18n.T("찾기 단축키"); Box.PreviewKeyDown += (s, e) => e.IsInputKey = true; Box.KeyDown += (s, e) => { e.SuppressKeyPress = e.Handled = true; if (e.KeyCode == Keys.Tab && e.Modifiers == 0) { Parent?.SelectNextControl(this, true, true, true, true); return; } _win = GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0; var k = Hotkey.Text(e.KeyData, _win); if (k.Length == 0) return; if (!Hotkey.Parse(k, out _, out _)) { Box.Text = I18n.T("Ctrl · Alt · Win 과 함께 눌러 주세요"); return; } Value = k; Changed?.Invoke(); }; Value = ""; }
    }

    /// <summary>색인 · 제외 · 서비스를 한 창에</summary>
    sealed class IndexForm : ThemedForm
    {
        IndexForm() { T.DpiScale = T.FormScale(this); Text = Modes.Fill("{S} 색인"); try { Icon = Modes.IconOf(Modes.Search) ?? Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { } ShowMinMax = false; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; KeyPreview = true; var wa = Screen.FromPoint(Cursor.Position).WorkingArea; ClientSize = new Size(Math.Min(T.Dpi(760), wa.Width - 40), Math.Min(T.Dpi(680), wa.Height - 40)); MinimumSize = new Size(T.Dpi(520), T.Dpi(400)); Build(); }
        void Build() { foreach (Control x in Controls.Cast<Control>().ToArray()) { Controls.Remove(x); x.Dispose(); } var p = KitForm.CardHost(f => { Action re = () => { if (!IsDisposed) BeginInvoke(new Action(Build)); }; f.Controls.Add(FindCards.Drives(this, re)); f.Controls.Add(FindCards.Service(this, re)); f.Controls.Add(FindCards.Exclude_(this)); f.Controls.Add(FindCards.Misc()); f.Controls.Add(FindCards.Everything(this, re)); }); Controls.Add(p); if (p.Tag is Action a) a(); }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { if (k == Keys.Escape) { Close(); return true; } return base.ProcessCmdKey(ref m, k); } public static void Open(IWin32Window o) { using (var f = new IndexForm()) f.ShowDialog(o); }
    }

    /// <summary>모드 고르기: 처음 물음 · '켤 때마다 묻기'</summary>
    sealed class ModePicker : ThemedForm
    {
        public Mode Got; readonly bool _first; string _start; ModePicker(bool first)
        {
            _first = first; T.DpiScale = T.FormScale(this); var t = T.Cur; Text = Kit.Meta.Name; ShowMinMax = false; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true; KeyPreview = true; FormBorderStyle = FormBorderStyle.FixedSingle; try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { } _start = first ? "command" : Modes.Start;
            var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = t.Window, Location = new Point(T.Dpi(26), Padding.Top + T.Dpi(10)) }; f.Controls.Add(new Label { AutoSize = true, Font = t.Header, ForeColor = t.Text, Text = I18n.T(first ? "SwiftHaul 이 세 가지 모드로 나뉘었습니다" : "무엇을 할까요?"), Margin = new Padding(0, 0, 0, T.Dpi(4)) }); f.Controls.Add(new Label { AutoSize = true, ForeColor = t.SubText, Text = I18n.T(first ? "켤 때 들어갈 모드를 고르세요. 창 위쪽 단추나 설정에서 언제든 바꿀 수 있습니다." : "창 위쪽 단추로 언제든 바꿀 수 있습니다."), Margin = new Padding(0, 0, 0, T.Dpi(14)) });
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = t.Window, Margin = Padding.Empty }; foreach (var m in Modes.All) { var mm = m; var c = new ModeCard(m) { On = m == (first ? Modes.Command : Modes.Last) }; c.Click += (s, e) => { foreach (ModeCard x in row.Controls) x.On = x == c; Got = mm; if (!first) { DialogResult = DialogResult.OK; Close(); } }; c.DoubleClick += (s, e) => Done(); row.Controls.Add(c); } Got = first ? Modes.Command : Modes.Last; f.Controls.Add(row);
            TCombo when = null; TCheck hot = null; if (first) { when = new TCombo(300, I18n.T("늘 고른 모드로"), I18n.T("마지막에 쓰던 모드로"), I18n.T("켤 때마다 묻기")) { SelectedIndex = 0 }; f.Controls.Add(L.Row(L.Text(I18n.T("다음부터는"), true), when)); var free = Host.Cur == null ? Hotkey.Default : Hotkey.Ideas.FirstOrDefault(k => Hotkey.Free(Host.Cur.Handle, k)); if (free != null && Hotkey.Key.Length == 0) { hot = new TCheck(I18n.F("{0} 을(를) 누르면 어디서든 바로 찾기 (창을 닫아도 뒤에서 기다림)", free)) { Checked = false, Margin = new Padding(0, T.Dpi(10), 0, 0) }; f.Controls.Add(hot); } var ok = new TButton("이대로 시작", BtnKind.Primary); ok.Click += (s, e) => { if (hot?.Checked == true) Hotkey.Key = free; Done(); }; var r2 = L.Row(ok); r2.Margin = new Padding(0, T.Dpi(16), 0, 0); f.Controls.Add(r2); }
            else { var ask = new TCheck("다음부터 묻지 않고 고른 모드로") { Checked = false, Margin = new Padding(0, T.Dpi(6), 0, 0) }; ask.CheckedChanged += (s, e) => _start = ask.Checked ? "" : "ask"; f.Controls.Add(ask); } Controls.Add(f); f.PerformLayout(); ClientSize = new Size(f.PreferredSize.Width + T.Dpi(46), f.PreferredSize.Height + Padding.Top + T.Dpi(34)); MinimumSize = MaximumSize = Size; FormClosing += (s, e) => { if (DialogResult != DialogResult.OK) return; if (first) Modes.Start = when.SelectedIndex == 1 ? "last" : when.SelectedIndex == 2 ? "ask" : Got.Id; else if (_start == "") Modes.Start = Got.Id; Modes.Last = Got; };
            Shown += (s, e) => { Activate(); row.Controls.OfType<ModeCard>().First(c => c.On).Focus(); };
        }
        void Done() { DialogResult = DialogResult.OK; Close(); }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { if (k == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; } if (k == Keys.Enter && (ActiveControl is ModeCard || !_first)) { Done(); return true; } int n = (int)(k - Keys.D1); if (n >= 0 && n < 3) { foreach (var c in Controls.OfType<FlowLayoutPanel>().SelectMany(p => p.Controls.OfType<FlowLayoutPanel>()).SelectMany(p => p.Controls.OfType<ModeCard>()).Where(c => c.M == Modes.All[n])) { c.Focus(); Got = c.M; foreach (ModeCard x in c.Parent.Controls) x.On = x == c; if (!_first) Done(); } return true; } return base.ProcessCmdKey(ref m, k); }
        /// <summary>고른 모드 (닫으면 null = 그대로)</summary>
        public static Mode Ask(IWin32Window o, bool first = false) { using (var f = new ModePicker(first)) { if (o != null) f.StartPosition = FormStartPosition.CenterParent; return f.ShowDialog(o) == DialogResult.OK ? f.Got : null; } }
        internal static ModePicker Make(bool first) => new ModePicker(first);
    }

    /// <summary>찾기 말 도움말: 눌러서 바로 써 봄</summary>
    static class FindHelp
    {
        static readonly (string g, (string q, string d)[] l)[] All =
        {
            ("기본", new[] { ("사진 2024", "두 낱말이 모두 든 이름"), ("jpg|png", "둘 가운데 하나라도"), ("!임시", "이 낱말이 없는 이름"), ("\"회의 기록\"", "빈칸까지 그대로"), ("<a|b> c", "묶기"), ("*.pdf", "* 는 여러 글자 · ? 는 한 글자 (이름 전체에 맞춤)"), ("ㅅㅈ", "초성만으로 (사진 · 숙제…)"), ("사진\\여행", "\\ 를 쓰면 폴더 경로까지") }),
            ("종류 · 크기 · 날짜", new[] { ("pic:", "그림 · video: 영상 · audio: 소리 · doc: 문서 · zip: 압축 · exe: 실행 파일"), ("ext:hwp;docx", "확장자"), ("folder:", "폴더만 · file: 파일만"), ("size:>100mb", "크기 (size:1gb..2gb · size:empty · size:large)"), ("dm:today", "수정한 날 (yesterday · thisweek · lastmonth · last3days · 2026-12 · >=2026-12-01)"), ("dc:thisweek", "만든 날 · rc: 최근 바뀐 날 · dr: 연 날") }),
            ("폴더", new[] { ("parent:D:\\사진", "이 폴더 바로 안"), ("under:D:\\사진", "이 폴더 아래 모두 (D:\\사진\\ 과 같음)"), ("empty:", "빈 폴더"), ("childcount:>100", "안에 든 개수 · child:*.mp4 이런 것이 든 폴더"), ("foldersize:>10gb", "안의 크기를 모두 더한 값"), ("depth:1", "몇 단계 아래인지") }),
            ("그림 · 소리 · 문서 (파일을 열어 보므로 조금 느림)", new[] { ("width:>3000", "너비 · height: 높이 · dimensions:1920x1080 · orientation:portrait"), ("taken:2025", "찍은 날 · camera: 카메라"), ("artist:", "가수 · album: 앨범 · title: 제목 · genre: 장르 · year: 연도 · track:"), ("length:>10min", "소리 · 영상의 길이 (length:3:20)"), ("author:", "만든 이 · pages: 쪽 수 · tag: 태그 · rating:5 별점") }),
            ("더", new[] { ("dupe:", "이름이 같은 것 · dupe:size;name 크기까지 같은 것 · unique: 하나뿐인 것"), ("attrib:h", "속성 (R H S A C E L) · attrib:-r 는 빼기"), ("len:>100", "이름 길이 · pathlen: 경로 길이"), ("regex:^img_\\d+", "정규식 · case: 대소문자 · ww: 낱말 전체 · wfn: 이름 전체"), ("startwith:새", "앞에서 · endwith: 뒤에서"), ("runcount:>3", "여기서 자주 연 것"), ("ext:txt;md content:할일", "파일 안의 글 (하나씩 열어 보므로 느림 — 다른 조건으로 먼저 좁히세요)"), ("count:50 sort:size", "개수 · 순서 정하기") }),
        };
        public static void Open(SearchView v)
        {
            string pick = null; Dialogs.Custom(v.FindForm(), I18n.T("찾기 말"), I18n.T("Everything 과 같은 말을 씁니다. 한 줄을 두 번 누르면 바로 써 봅니다."), new[] { "닫기" }, b => { var l = new TList { Width = T.Dpi(720), Height = Math.Min(T.Dpi(460), Screen.FromControl(v).WorkingArea.Height - T.Dpi(260)), Sortable = false }; l.Col("이렇게", 190).Col("뜻", 500); l.SetRows(All.SelectMany(g => new[] { new TRow(null, "— " + I18n.T(g.g), "") { Fore = T.Cur.Accent } }.Concat(g.l.Select(x => new TRow(x.q, x.q, I18n.T(x.d)))))); l.RowActivated += r => { if (r.Tag is string s) { pick = s; b.DialogResult = DialogResult.Cancel; b.Close(); } }; b.Body.Controls.Add(l); }, 780); if (pick != null) v.SetText(pick);
        }
    }

    /// <summary>Everything 의 설정을 읽기만 함: Everything.ini · Filters.csv · Bookmarks.csv</summary>
    public static class EverythingImport
    {
        public sealed class Got { public List<string> Folders = new List<string>(), Extra = new List<string>(); public string Files = "", Only = "", Hot = ""; public bool Hidden, System; public List<RunLog.Filter> Filters = new List<RunLog.Filter>(); public List<RunLog.Mark> Marks = new List<RunLog.Mark>(); public bool Any => Folders.Count + Filters.Count + Marks.Count + Extra.Count > 0 || Files.Length + Only.Length + Hot.Length > 0 || Hidden || System; }
        public static string Find() { foreach (var d in new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Everything"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Everything"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Everything") }) foreach (var n in new[] { "Everything.ini", "Everything-1.5a.ini", "Everything-1.5.ini" }) { var p = Path.Combine(d, n); if (File.Exists(p)) return p; } return null; }
        static readonly HashSet<string> Std = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "everything", "audio", "compressed", "document", "executable", "folder", "picture", "image", "video" };
        public static Got Read(string ini)
        {
            var g = new Got(); var m = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var l in Shared(ini).Replace("\r", "").Split('\n')) { int i = l.IndexOf('='); if (i > 0) m[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim(); } string V(string k) => m.TryGetValue(k, out var v) ? v : ""; List<string> Q(string s) => Regex.Matches(s, "\"((?:[^\"\\\\]|\\\\.)*)\"").Cast<System.Text.RegularExpressions.Match>().Select(x => x.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"")).Where(x => x.Length > 0).ToList();
            if (V("exclude_list_enabled") != "0") { g.Folders = Q(V("exclude_folders")).Select(x => x.TrimEnd('\\')).Where(x => x.Length > 1).ToList(); g.Files = V("exclude_files").Trim('"'); g.Only = V("include_only_files").Trim('"'); } g.Hidden = V("exclude_hidden_files_and_folders") == "1"; g.System = V("exclude_system_files_and_folders") == "1"; g.Extra = Q(V("folders")).Select(x => x.TrimEnd('\\')).ToList();
            foreach (var k in new[] { "toggle_window_key", "show_window_key", "new_window_key" }) if (int.TryParse(V(k), out int h) && h > 0 && g.Hot.Length == 0) { int f = h >> 8; g.Hot = Hotkey.Text((Keys)(h & 0xFF) | ((f & 1) != 0 ? Keys.Control : 0) | ((f & 2) != 0 ? Keys.Alt : 0) | ((f & 4) != 0 ? Keys.Shift : 0), (f & 8) != 0); }
            string dir = Path.GetDirectoryName(ini); foreach (var r in Csv(Path.Combine(dir, "Filters.csv"))) { var n = G(r, "Name"); var s = G(r, "Search"); if (n.Length == 0 || s.Length == 0 || Std.Contains(n)) continue; g.Filters.Add(new RunLog.Filter { Name = n, Query = Pre(r) + s, Macro = G(r, "Macro"), Own = true }); } foreach (var r in Csv(Path.Combine(dir, "Bookmarks.csv"))) { var s = G(r, "Search"); var n = G(r, "Name"); if (n.Length == 0 && s.Length == 0) continue; var so = G(r, "Sort").ToLowerInvariant(); g.Marks.Add(new RunLog.Mark { Name = n.Length > 0 ? n : s, Query = s, Sort = so.Contains("size") ? "size" : so.Contains("path") ? "path" : so.Contains("created") ? "created" : so.Contains("date") ? "time" : so.Contains("ext") ? "ext" : "name", Desc = G(r, "Sort Ascending") == "0", Opt = 96 | (On(r, "Case") ? 1 : 0) | (On(r, "Whole Word") ? 2 : 0) | (On(r, "Path") ? 4 : 0) | (On(r, "Diacritics") ? 8 : 0) | (On(r, "Regex") ? 16 : 0) }); } return g;
        }
        static bool On(Dictionary<string, string> r, string k) => G(r, k) == "1"; static string Pre(Dictionary<string, string> r) => (On(r, "Regex") ? "regex:" : "") + (On(r, "Case") ? "case:" : "") + (On(r, "Path") ? "path:" : ""); static string G(Dictionary<string, string> r, string k) => r.TryGetValue(k, out var v) ? v : "";
        static string Shared(string f) { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd(); }
        static List<Dictionary<string, string>> Csv(string f) { var l = new List<Dictionary<string, string>>(); if (!File.Exists(f)) return l; var rows = ListFile.Rows(Shared(f)); if (rows.Count == 0) return l; foreach (var r in rows.Skip(1)) { var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); for (int i = 0; i < Math.Min(r.Count, rows[0].Count); i++) d[rows[0][i].Trim()] = r[i]; l.Add(d); } return l; }
        public static string Run(IWin32Window o, string ini)
        {
            ini = ini ?? Find(); if (ini == null) { using (var d = new OpenFileDialog { Title = I18n.T("Everything.ini 고르기"), Filter = "Everything*.ini|Everything*.ini|*.ini|*.ini" }) { if (d.ShowDialog(o) != DialogResult.OK) return null; ini = d.FileName; } } var g = Read(ini); if (!g.Any) return I18n.T("옮겨 올 설정이 없습니다 (모두 기본값).");
            var c = new[] { new TCheck(I18n.F("제외할 것 (폴더 {0}개)", g.Folders.Count)) { Checked = true, Enabled = g.Folders.Count > 0 || g.Files.Length + g.Only.Length > 0 || g.Hidden || g.System }, new TCheck(I18n.F("거르개 {0}개 (직접 만든 것)", g.Filters.Count)) { Checked = true, Enabled = g.Filters.Count > 0 }, new TCheck(I18n.F("즐겨찾기 {0}개", g.Marks.Count)) { Checked = true, Enabled = g.Marks.Count > 0 }, new TCheck(I18n.F("더한 폴더 {0}개", g.Extra.Count)) { Checked = true, Enabled = g.Extra.Count > 0 }, new TCheck(g.Hot.Length > 0 ? I18n.F("단축키 {0} (Everything 이 켜져 있는 동안에는 그쪽이 씀)", g.Hot) : I18n.T("단축키 (정한 것 없음)")) { Checked = false, Enabled = g.Hot.Length > 0 } };
            if (Dialogs.Custom(o, I18n.T("Everything 에서 옮겨 오기"), I18n.T("고른 것을 지금 설정에 더합니다."), new[] { "옮겨 오기", "취소" }, b => { foreach (var x in c) b.Body.Controls.Add(x); }) != 0) return null; return Apply(g, c.Select(x => x.Enabled && x.Checked).ToArray());
        }
        public static string Apply(Got g, bool[] w)
        {
            RunLog.Load(); int n = 0; if (w[0]) { var e = Search.Ex; string Add(string a, string b) => string.Join(";", (a + ";" + b).Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct()); Hub.SaveExclude(new Exclude { Folders = e.Folders.Concat(g.Folders).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), Files = Add(e.Files, g.Files), Only = Add(e.Only, g.Only), Hidden = e.Hidden || g.Hidden, System = e.System || g.System }); n++; }
            if (w[1]) { foreach (var f in g.Filters) { RunLog.Own.RemoveAll(x => x.Name == f.Name); RunLog.Own.Add(f); } n++; } if (w[2]) { foreach (var f in g.Marks) { RunLog.Marks.RemoveAll(x => x.Name == f.Name); RunLog.Marks.Add(f); } n++; } if (w[3]) { Hub.Extra = Hub.Extra.Concat(g.Extra).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); Hub.I?.Wake(); n++; } string tail = ""; if (w[4]) { if (Host.Cur == null || Hotkey.Free(Host.Cur.Handle, g.Hot)) { Hotkey.Key = g.Hot; Host.Cur?.ApplyHotkey(true); n++; } else tail = "\n" + I18n.F("{0} 은(는) 다른 프로그램이 이미 쓰고 있어 쓸 수 없습니다. 다른 키를 골라 주세요.", g.Hot); } RunLog.Changed(); SearchView.Live?.Refresh_(); return I18n.F("{0}가지를 옮겨 왔습니다.", n) + tail;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;
using MapNow.Find;

namespace MapNow
{
    public sealed class MainForm : KitForm
    {
        static Dictionary<string, object> _pending;
        static bool _fromShell;
        static NotifyIcon _tray;
        static readonly List<string> _newSrc = new List<string>();
        static string _newDest;
        static int _newOp, _after;
        static Job _sel;
        public static MainForm Cur;
        Timer _tick;
        Action _refresh;

        public override string UpdateBlock => Jobs.Active.Any() || UndoLog.Busy ? "아직 복사 · 이동하는 중입니다. 끝나면 업데이트할 수 있습니다." : null;
        public MainForm(Dictionary<string, object> req) : base(1240, 780)
        {
            Cur = this;
            if (req != null) _pending = req;
            AddFillPage("search", "찾기", "\uE721", BuildSearch);
            AddFillPage("files", "파일", "\uE8B7", BuildFiles);
            AddFillPage("jobs", "작업", "\uE8AB", BuildJobs);
            AddPage("new", "새 작업", "\uE710", BuildNew);
            ExtraSettings = BuildMore;
            AddSettingsPage(); _menu = Nav.Items.ToList(); Menu_();
            _modes = new ModeBar { Height = TitleH }; _modes.Pick += m => SetMode(m); Controls.Add(_modes); _modes.BringToFront(); Text = Title(Modes.Now); PlaceModes();
            AllowDrop = true;
            DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) BeginInvoke(new Action(() => AddSources(f))); };
            Jobs.Changed += OnJobsChanged;
            Shown += (s, e) =>
            {
                Modes.Identify(this, Modes.Now); bool first = _pending == null && !SetupWizard.Done && !DevShot.On;
                if (_pending != null) { if (MiniJson.Str(_pending, "op") != "open") ShowPage("jobs"); var p = _pending; _pending = null; BeginInvoke(new Action(() => Handle(p))); }
                if (first) BeginInvoke(new Action(() => { SetupWizard.Open(this, null); AfterAsk(); })); else if (!Modes.Asked && !DevShot.On && !Rebuilding) BeginInvoke(new Action(() => { var m = ModePicker.Ask(this, true); if (m != null) SetMode(m); AfterAsk(); }));
            };
            FormClosing += (s, e) =>
            {
                if (Rebuilding || DevShot.On) return;
                if (UndoLog.Busy && e.CloseReason == CloseReason.UserClosing && Host.Cur?.Stay != true) { Dialogs.Info(this, I18n.T("되돌리는 중입니다. 끝난 뒤에 닫아 주세요.")); e.Cancel = true; return; }
                var act = Jobs.Active.ToList();
                if (act.Count > 0 && e.CloseReason == CloseReason.UserClosing &&
                    !Dialogs.Confirm(this, I18n.F("진행 중이거나 기다리는 작업이 {0}개 있습니다. 닫으면 모두 취소합니다 (다 쓴 파일은 남고, 쓰던 파일은 지웁니다). 닫을까요?", act.Count), "취소하고 닫기", "계속 작업", true))
                { e.Cancel = true; return; }
                foreach (var j in act) { j.Held = true; j.Cancel(); }
            };
            FormClosed += (s, e) =>
            {
                Jobs.Changed -= OnJobsChanged;
                _tick?.Dispose(); _tick = null;
                if (!Rebuilding) { _tray?.Dispose(); _tray = null; }
                if (Cur == this) Cur = null;
            };
        }

        // ═══════════ 모드: 같은 창에서 내용만 바꿈 ═══════════
        readonly ModeBar _modes; readonly List<TNav.Item> _menu; public SearchView Search => SearchView.Live != null && Page == "search" ? SearchView.Live : null;
        static readonly Dictionary<string, string> _at = new Dictionary<string, string>();   // 모드마다 보던 화면
        static string Home(Mode m) => m == Modes.Search ? "search" : m == Modes.MV ? "jobs" : "files";
        /// <summary>왼쪽 메뉴를 모드에 맞게</summary>
        void Menu_() { var on = Modes.Now == Modes.Search ? new[] { "search", "settings" } : Modes.Now == Modes.MV ? new[] { "jobs", "new", "settings" } : new[] { "files", "jobs", "new", "settings" }; Nav.Items.Clear(); foreach (var i in _menu) if (i.Separator || on.Contains(i.Key)) Nav.Items.Add(i); Nav.Invalidate(); if (Page == null && Fresh) { StartPage = Home(Modes.Now); Fresh = false; } }
        /// <summary>새로 여는 창 (테마를 바꿔 다시 만든 창이면 보던 화면 그대로)</summary>
        public static bool Fresh = true; static string Title(Mode m) => m.Name + " — " + Kit.Meta.Name;
        public void SetMode(Mode m, string page = null)
        {
            if (m == null) return; bool same = m == Modes.Now; if (same && page == null && Page != null) { if (Page == "settings") ShowPage(Home(m)); return; } if (Page != null && Page != "settings") _at[Modes.Now.Id] = Page; Modes.Now = m; Modes.Last = m; Menu_(); Text = Title(m); ShowPage(page ?? (_at.TryGetValue(m.Id, out var p) ? p : Home(m))); _modes.Invalidate(); Invalidate(new Rectangle(0, 0, Width, TitleH)); Modes.Identify(this, m);
        }
        void PlaceModes() { if (_modes == null) return; int x = T.Dpi(36), room = Math.Max(T.Dpi(120), ClientSize.Width - T.Dpi(142) - x); _modes.Small = _modes.Wanted(false) > room; _modes.SetBounds(x, 0, room, TitleH - 1); _modes.Invalidate(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); PlaceModes(); }
        /// <summary>처음 물음이 끝난 뒤: 고른 대로</summary>
        void AfterAsk() { Modes.Asked = true; Host.Cur?.ApplyHotkey(true); var m = Modes.AtStart(); if (m != null && m != Modes.Now) SetMode(m); }
        public void Do(Dictionary<string, object> r) => Handle(r);
        // ═══════════ 되돌리기 (모든 모드가 함께 씀) ═══════════
        static Form Front => Form.ActiveForm ?? Cur;
        /// <summary>마지막 일을 되돌림 · 다시 함. which = 목록에서 고른 것</summary>
        public static void UndoNow(bool again, UndoItem which = null)
        {
            var i = which ?? (again ? UndoLog.Redo : UndoLog.Next); if (i == null) return; var f = Front; if (UndoLog.Busy) { Dialogs.Info(f, I18n.T("다른 되돌리기가 끝난 뒤에 해 주세요.")); return; }
            if (i.Dead) { var r = UndoLog.Real; if (which != null || r == null) { Dialogs.Info(f, I18n.F("이 일은 되돌릴 수 없습니다: {0}", i.Title)); if (which == null) UndoLog.Unblock(); return; } if (!Dialogs.Confirm(f, I18n.F("마지막에 한 일은 되돌릴 수 없습니다: {0}\n\n그 전에 한 일을 되돌릴까요?\n{1}", i.Title, r.Title), "되돌리기")) return; UndoLog.Unblock(); i = r; } if (!again && i.Warn != null && !Dialogs.Confirm(f, i.Title + "\n\n" + i.Warn + " " + I18n.T("나머지만 되돌릴까요?"), "되돌리기")) return;
            System.Threading.Tasks.Task.Run(() => { List<string> bad; try { bad = again ? UndoLog.Again() : UndoLog.Undo(i); } catch (Exception ex) { bad = new List<string> { ex.Message }; } if (bad.Count > 0) (Cur as Control ?? Host.Cur)?.BeginInvoke(new Action(() => Dialogs.Info(Front, I18n.F(again ? "다시 하지 못한 것이 {0}개 있습니다." : "되돌리지 못한 것이 {0}개 있습니다.", bad.Count) + "\n\n" + string.Join("\n", bad.Take(8).Select(b => "· " + b)), i.Title))); });
        }
        public static void UndoList(IWin32Window o) { var l = UndoLog.All(); if (l.Count == 0) return; int k = Dialogs.Pick(o, I18n.T("되돌릴 일을 고르세요. 가운데 것만 골라 되돌릴 수도 있습니다."), l.Select(x => x.Time.ToString("HH:mm") + "   " + x.Title).ToList(), 0, I18n.T("되돌리기")); if (k >= 0) UndoNow(false, l[k]); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 뒤에서 기다릴 것이면 창만 닫음: 업데이트 설치는 완전히 끝낼 때
            bool k = Kit.Relaunching; if (Host.Cur?.Stay == true && e.CloseReason == CloseReason.UserClosing) Kit.Relaunching = true; try { base.OnFormClosing(e); } finally { Kit.Relaunching = k; }
        }

        static void Post(Action a)
        {
            var f = Cur;
            if (f == null || f.IsDisposed || !f.IsHandleCreated) return;
            try { f.BeginInvoke(a); } catch { }
        }

        void OnJobsChanged() => Post(() => { if (Cur == this) _refresh?.Invoke(); });

        // ═══════════ 탐색기 · 다른 MapNow 에서 온 요청 ═══════════
        void Handle(Dictionary<string, object> req)
        {
            try
            {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                string op = MiniJson.Str(req, "op") ?? "ask", dest = MiniJson.Str(req, "dest");
                if (op == "open") { if (Page != "files") ShowPage("files"); var d2 = MiniJson.Str(req, "dest2"); if (!string.IsNullOrEmpty(d2)) Fm.Cur.Oth.GoText(d2); if (!string.IsNullOrEmpty(dest)) Fm.Cur.Act.GoText(dest); return; }
                var src = (MiniJson.Arr(MiniJson.Get(req, "src")) ?? new List<object>()).OfType<string>().Where(x => x.Trim().Length > 0).ToList();
                if (src.Count == 0) return;
                JobSpec spec;
                var kind = op == "move" ? OpKind.Move : op == "copy" ? OpKind.Copy : (OpKind?)null;
                if (dest == null) spec = Dlg.Where(this, src, kind);
                else spec = Prefs.Spec(kind ?? OpKind.Copy, src, dest);
                if (spec == null) return;
                _fromShell = true;
                Start(spec);
            }
            catch (Exception ex) { Kit.Log("요청 처리 실패: " + ex); Dialogs.Error(this, ex.Message); }
        }

        public static Job Start(JobSpec spec)
        {
            var j = Jobs.Add(spec, x => { x.Ask = AskUi; x.Confirm = ConfirmUi; x.Finished += OnFinished; });
            _sel = j;
            Post(() => { if (Modes.Now == Modes.Search) Cur?.SetMode(Modes.MV, "jobs"); else Cur?.ShowPage("jobs"); });
            return j;
        }

        /// <summary>파일 화면에서 시작한 작업: 대기열에만 넣고 화면은 그대로 (진행은 아래 선반 · 왼쪽 '작업' 에)</summary>
        public static Job StartQuiet(JobSpec spec) { var j = Jobs.Add(spec, x => { x.Ask = AskUi; x.Confirm = ConfirmUi; x.Finished += OnFinished; }); _sel = j; return j; }

        // ═══════════ 파일 (두 창 파일 관리자) ═══════════
        Control BuildFiles() { Nav.Visible = false; return new Fm(this); }
        Control BuildSearch() { Nav.Visible = false; return new SearchView(this, null); }
        protected override void OnLeavePage(string key) { if (key == "files" || key == "search") Nav.Visible = true; }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) { if ((keyData & Keys.Modifiers) == Keys.Alt && (keyData & Keys.KeyCode) >= Keys.D1 && (keyData & Keys.KeyCode) <= Keys.D3) { SetMode(Modes.All[(keyData & Keys.KeyCode) - Keys.D1]); return true; } if ((keyData == (Keys.Control | Keys.Z) || keyData == (Keys.Control | Keys.Y)) && (Page == "jobs" || Page == "new") && !(ActiveControl is TextBoxBase)) { UndoNow(keyData == (Keys.Control | Keys.Y)); return true; } if (Page == "search" && Search != null && Search.Key(keyData)) return true; if (Page == "files" && Fm.Cur != null && Fm.Cur.Key(keyData)) return true; return base.ProcessCmdKey(ref msg, keyData); }

        static (ConflictChoice, bool) AskUi(Job j, ConflictInfo ci)
        {
            var res = (ConflictChoice.Skip, false);
            var f = Cur; if (f == null || f.IsDisposed) { try { Host.Cur?.Invoke(new Action(() => res = Dlg.Conflict(Form.ActiveForm, ci))); } catch { } return res; }
            try { f.Invoke(new Action(() => { _sel = j; if (f.Page != "files" && f.Page != "search") { f.ShowPage("jobs"); f.Activate(); } res = Dlg.Conflict(f, ci); })); } catch { }
            return res;
        }
        static bool ConfirmUi(Job j, string msg)
        {
            bool ok = false; var f = Cur;
            if (f == null || f.IsDisposed) { try { Host.Cur?.Invoke(new Action(() => ok = Dialogs.Confirm(Form.ActiveForm, msg, "계속", "멈추기", true))); } catch { } return ok; }
            try { f.Invoke(new Action(() => ok = Dialogs.Confirm(f, msg, "계속", "멈추기", true))); } catch { }
            return ok;
        }

        static void OnFinished(Job j) => Post(() => Cur?.AfterJob(j));

        void AfterJob(Job j)
        {
            if (DevShot.On) return;
            string title = j.State == JobState.Done ? I18n.T("다 됐습니다") : j.State == JobState.Canceled ? I18n.T("취소했습니다") : I18n.T("끝났지만 실패한 항목이 있습니다");
            string body = Summary(j);
            if (Prefs.Notify && (Form.ActiveForm != this || WindowState == FormWindowState.Minimized))
            {
                try
                {
                    if (_tray == null) { _tray = new NotifyIcon { Icon = Icon, Text = "SwiftHaul", Visible = true }; NoFlicker.KeepTrayIcon(_tray); _tray.BalloonTipClicked += (s, e) => { Post(() => { var f = Cur; if (f == null) return; if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal; f.Activate(); }); }; }
                    _tray.Visible = true;
                    _tray.ShowBalloonTip(6000, "SwiftHaul — " + title, body, j.Failed.Count > 0 ? ToolTipIcon.Warning : ToolTipIcon.Info);
                }
                catch (Exception ex) { Kit.Log("알림 실패: " + ex.Message); }
            }
            if (Prefs.Sound) try { (j.Failed.Count > 0 ? System.Media.SystemSounds.Exclamation : System.Media.SystemSounds.Asterisk).Play(); } catch { }
            if (Jobs.Active.Any()) return;
            // 모두 끝남
            bool clean = Jobs.All.All(x => x.State == JobState.Done);
            switch (_after)
            {
                case 1: _after = 0; Banner("작업이 모두 끝나 PC 를 절전 모드로 바꿉니다."); Timer(3000, () => Native.SetSuspendState(false, false, false)); return;
                case 2:
                    _after = 0;
                    Kit.Run("shutdown.exe", "/s /t 60 /c \"" + I18n.T("SwiftHaul: 작업이 모두 끝나 1분 뒤 PC 를 끕니다.") + "\"", 5000);
                    Banner("작업이 모두 끝나 1분 뒤 PC 를 끕니다.", ("끄기 취소", () => { Kit.Run("shutdown.exe", "/a", 5000); Banner(null); }, true));
                    return;
                case 3: _after = 0; Timer(1500, Close); return;
            }
            if (Labs.On("autoclose") && _fromShell && clean) Timer(1500, Close);
        }

        static void Timer(int ms, Action a) { var t = new Timer { Interval = ms }; t.Tick += (s, e) => { t.Dispose(); a(); }; t.Start(); }

        public static string Summary(Job j)
        {
            double secs = Math.Max(0.001, j.Elapsed.TotalSeconds);
            string s = I18n.F("파일 {0}개 · {1} · {2} ({3}/s)", j.DoneFiles.ToString("N0"), Kit.Size(j.CopiedBytes), Dur(secs), Kit.Size(j.CopiedBytes / secs));
            if (j.Spec.Runner != null && j.CopiedBytes == 0) s = I18n.F("파일 {0}개", j.DoneFiles.ToString("N0")) + " · " + Dur(secs);
            if (j.SkippedFiles > 0) s += " · " + I18n.F("건너뜀 {0}개", j.SkippedFiles);
            if (j.Renamed > 0) s += " · " + I18n.F("이름만 바꿈 {0}개", j.Renamed);
            if (j.Failed.Count > 0) s += " · " + I18n.F("실패 {0}개", j.Failed.Count);
            if (j.Spec.Verify && j.State == JobState.Done) s += " · " + I18n.T("검증 통과");
            return s;
        }
        public static string Dur(double sec) => sec < 60 ? I18n.F("{0}초", sec.ToString(sec < 10 ? "0.0" : "0")) : sec < 3600 ? I18n.F("{0}분 {1}초", (int)(sec / 60), (int)(sec % 60)) : I18n.F("{0}시간 {1}분", (int)(sec / 3600), (int)(sec % 3600 / 60));

        internal static string StateText(Job j)
        {
            switch (j.State)
            {
                case JobState.Queued: return I18n.T(j.Held ? "보류" : "대기");
                case JobState.Running: return I18n.T(!j.ScanDone && j.TotalFiles == 0 ? "준비 중" : j.Spec.Op == OpKind.Move ? "이동 중" : "복사 중");
                case JobState.Paused: return I18n.T("일시정지");
                case JobState.Done: return I18n.T("완료");
                case JobState.Canceled: return I18n.T("취소됨");
                default: return I18n.T("실패 있음");
            }
        }

        // ═══════════ 작업 ═══════════
        Control BuildJobs()
        {
            var t = T.Cur;
            var p = new Panel { BackColor = t.Window };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = t.Window, Padding = new Padding(T.Dpi(18), T.Dpi(12), T.Dpi(18), T.Dpi(8)) };
            var bNew = new TButton("새 작업…", BtnKind.Primary, ""); bNew.Click += (s, e) => ShowPage("new");
            var bPause = new TButton("모두 일시정지", BtnKind.Normal, ""); bPause.Click += (s, e) => { foreach (var j in Jobs.Active) j.Pause(); _refresh?.Invoke(); };
            var bRes = new TButton("모두 계속", BtnKind.Normal, ""); bRes.Click += (s, e) => { foreach (var j in Jobs.Active) { j.Held = false; j.Resume(); } Jobs.Pump(); _refresh?.Invoke(); };
            var bClr = new TButton("끝난 것 지우기", BtnKind.Normal, ""); bClr.Click += (s, e) => { Jobs.ClearDone(); };
            var after = new TCombo(190, I18n.T("아무것도 안 함"), I18n.T("절전"), I18n.T("PC 끄기"), I18n.T("SwiftHaul 닫기")) { SelectedIndex = _after };
            after.SelectedIndexChanged += (s, e) =>
            {
                if (after.SelectedIndex == 2 && _after != 2 && !Dialogs.Confirm(this, I18n.T("작업이 모두 끝나면 1분 뒤 PC 를 끕니다 (그 사이 '끄기 취소' 가능). 저장하지 않은 문서가 있으면 잃을 수 있습니다. 켤까요?"), "켜기", "취소", true)) { after.SelectedIndex = _after; return; }
                _after = after.SelectedIndex;
            };
            var lbl = L.Text(I18n.T("다 끝나면"), true); lbl.Margin = new Padding(T.Dpi(18), T.Dpi(8), T.Dpi(6), 0);
            var bUndo = new TButton("되돌리기", BtnKind.Normal, "\uE7A7") { Enabled = UndoLog.Next != null }; bUndo.Click += (s, e) => UndoNow(false); Action undoCh = () => { try { if (bUndo.IsHandleCreated && !bUndo.IsDisposed) bUndo.BeginInvoke(new Action(() => bUndo.Enabled = UndoLog.Next != null)); } catch { } }; UndoLog.Changed += undoCh; bUndo.Disposed += (s, e) => UndoLog.Changed -= undoCh;
            foreach (var c in new Control[] { bNew, bPause, bRes, bClr, bUndo }) { c.Margin = new Padding(0, 0, T.Dpi(6), 0); bar.Controls.Add(c); }
            bar.Controls.Add(lbl); bar.Controls.Add(after);

            var list = new TList { Dock = DockStyle.Top, Height = T.Dpi(190), Sortable = false, BarColumn = 2 };
            list.Col("상태", 110).Col("작업 내용", 330).Col("진행", 160).Col("속도", 110).Col("남은 시간", 110);
            list.SetRowHeight(30);
            var listHost = new Panel { Dock = DockStyle.Top, Height = T.Dpi(190) + T.Dpi(2), Padding = new Padding(T.Dpi(18), 0, T.Dpi(18), 0), BackColor = t.Window };
            listHost.Controls.Add(list);

            // ── 고른 작업 자세히 ──
            var det = new Panel { Dock = DockStyle.Fill, BackColor = t.Window, Padding = new Padding(T.Dpi(18), T.Dpi(12), T.Dpi(18), T.Dpi(12)), AutoScroll = true }; DarkBars.On(det);
            var title = new Label { AutoSize = false, AutoEllipsis = true, Font = t.Header, ForeColor = t.Text, BackColor = t.Window, Height = T.Fh(32) };
            var path = new Label { AutoSize = false, AutoEllipsis = true, ForeColor = t.SubText, BackColor = t.Window, Height = T.Fh(22) };
            var prog = new TProgress(600);
            var stats = new Label { AutoSize = false, ForeColor = t.Text, BackColor = t.Window, Height = T.Fh(44) };
            var graph = new SpeedGraph(600, T.Dpi(130));
            var cur = new Label { AutoSize = false, AutoEllipsis = true, ForeColor = t.SubText, BackColor = t.Window, Height = T.Fh(22) };
            var plan = new Label { AutoSize = false, AutoEllipsis = true, ForeColor = t.SubText, BackColor = t.Window, Height = T.Fh(22), Font = t.Small };
            var bPR = new TButton("일시정지", BtnKind.Normal, "");
            var bCancel = new TButton("취소", BtnKind.Danger, "");
            var bHold = new TButton("보류", BtnKind.Normal, "");
            var bRetry = new TButton("실패한 것 다시", BtnKind.Primary, "");
            var bFail = new TButton("실패 · 알림 보기", BtnKind.Normal, "");
            var bOpen = new TButton("대상 폴더 열기", BtnKind.Normal, "");
            var bRemove = new TButton("목록에서 빼기", BtnKind.Ghost, "");
            var btns = L.Row(bPR, bCancel, bHold, bRetry, bFail, bOpen, bRemove);
            var empty = new DropZone(T.Dpi(640), T.Dpi(250)) { Title = "작업이 없습니다", Hint = "파일 · 폴더를 여기에 끌어다 놓거나, 탐색기에서 오른쪽 클릭 › SwiftHaul 을 쓰세요.\n같은 디스크를 쓰는 작업은 차례로, 다른 디스크끼리는 동시에 처리합니다." };
            empty.Dropped += AddSources;
            empty.Click += (s, e) => ShowPage("new");
            int y = 0;
            foreach (var c in new Control[] { title, path, prog, stats, graph, cur, plan, btns })
            {
                c.Location = new Point(det.Padding.Left, det.Padding.Top + y);
                y += c.Height + T.Dpi(c == prog ? 12 : c == graph ? 10 : 4);
                det.Controls.Add(c);
            }
            det.Controls.Add(empty);
            void Lay()
            {
                int w = det.ClientSize.Width - det.Padding.Horizontal;
                foreach (var c in new Control[] { title, path, prog, stats, graph, cur, plan }) c.Width = Math.Max(T.Dpi(200), w);
                empty.Location = new Point(Math.Max(0, (det.ClientSize.Width - empty.Width) / 2), T.Dpi(20));
            }
            det.Resize += (s, e) => Lay();

            Job Sel() => _sel != null && Jobs.All.Contains(_sel) ? _sel : null;
            list.SelectedIndexChanged += (s, e) => { var r = list.SelectedRows.FirstOrDefault(); if (r?.Tag is Job j) { _sel = j; Detail(); } };

            bPR.Click += (s, e) => { var j = Sel(); if (j == null) return; if (j.State == JobState.Paused) j.Resume(); else j.Pause(); Detail(); };
            bCancel.Click += (s, e) =>
            {
                var j = Sel(); if (j == null) return;
                if (j.State == JobState.Queued) { j.Cancel(); j.State = JobState.Canceled; Jobs.Pump(); _refresh?.Invoke(); return; }
                if (Dialogs.Confirm(this, I18n.T("이 작업을 취소할까요? 다 쓴 파일은 남고, 쓰던 파일은 지웁니다."), "작업 취소", "계속", true)) j.Cancel();
            };
            bHold.Click += (s, e) => { var j = Sel(); if (j == null || j.State != JobState.Queued) return; j.Held = !j.Held; Jobs.Pump(); _refresh?.Invoke(); };
            bRetry.Click += (s, e) => { var j = Sel(); if (j == null) return; var n = Jobs.RetryFailed(j); if (n != null) { foreach (var x in Jobs.All.Where(x => x.Ask == null)) { x.Ask = AskUi; x.Confirm = ConfirmUi; } n.Finished += OnFinished; _sel = n; } else Dialogs.Info(this, I18n.T("다시 할 항목이 없습니다 (원본이 없어졌거나 실패가 없음).")); };
            bFail.Click += (s, e) => { var j = Sel(); if (j != null) ShowFailed(j); };
            bOpen.Click += (s, e) => { var j = Sel(); if (j == null) return; if (Device.Is(j.Spec.Dest)) { try { Kit.Open("explorer.exe"); } catch { } } else Kit.Open(j.Spec.Dest); };
            bRemove.Click += (s, e) => { var j = Sel(); if (j == null) return; if (j.State == JobState.Running || j.State == JobState.Paused) { Dialogs.Info(this, I18n.T("진행 중인 작업은 먼저 취소하세요.")); return; } Jobs.Remove(j); _sel = null; };

            var rows = new Dictionary<Job, TRow>();
            void Rows()
            {
                var all = Jobs.All.ToList();
                bool changed = all.Count != rows.Count || all.Any(j => !rows.ContainsKey(j));
                if (changed)
                {
                    rows.Clear();
                    foreach (var j in all) rows[j] = new TRow(j, "", "", "", "", "");
                }
                foreach (var kv in rows)
                {
                    var j = kv.Key; var r = kv.Value;
                    double frac = j.WorkTotal > 0 ? (double)j.Work / j.WorkTotal : j.State == JobState.Done ? 1 : 0;
                    double spd = j.State == JobState.Running ? Program.Speed(j) : 0;
                    r.Cells[0] = StateText(j);
                    r.Cells[1] = j.Name;
                    r.Cells[2] = j.State == JobState.Done ? "100%" : (frac * 100).ToString("0") + "%" + (j.ScanDone ? "" : "+");
                    r.Cells[3] = spd > 0 ? Kit.Size(spd) + "/s" : j.State == JobState.Done || j.State == JobState.Failed ? Kit.Size(j.CopiedBytes / Math.Max(0.001, j.Elapsed.TotalSeconds)) + "/s" : "";
                    r.Cells[4] = j.State == JobState.Running && j.ScanDone && spd > 0 ? Program.Eta((j.WorkTotal - j.Work) / spd) : j.State == JobState.Done || j.State == JobState.Failed ? Dur(j.Elapsed.TotalSeconds) : "";
                    r.Bar = j.State == JobState.Done ? 1 : frac;
                    r.Fore = j.State == JobState.Failed || j.Failed.Count > 0 ? t.Danger : j.State == JobState.Done ? (Color?)t.Good : null;
                }
                if (changed)
                {
                    list.SetRows(all.Select(j => rows[j]));
                    var sj = Sel() ?? all.LastOrDefault(j => j.State == JobState.Running) ?? all.LastOrDefault();
                    _sel = sj;
                    int idx = sj != null ? all.IndexOf(sj) : -1;
                    if (idx >= 0) { list.SelectedIndices.Clear(); list.SelectedIndices.Add(idx); }
                }
                else list.RefreshRows();
            }

            void Detail()
            {
                var j = Sel();
                bool has = j != null;
                foreach (var c in new Control[] { title, path, prog, stats, graph, cur, plan, btns }) c.Visible = has;
                empty.Visible = !has && Jobs.All.Count == 0;
                if (!has) return;
                title.Text = StateText(j) + " — " + (j.Spec.Sources.Count == 1 ? Device.Leaf(j.Spec.Sources[0]) : I18n.F("{0}개 항목", j.Spec.Sources.Count));
                path.Text = (j.Spec.Sources.Count == 1 || Device.Is(j.Spec.Sources[0]) ? j.Spec.Sources[0] : Path.GetDirectoryName(j.Spec.Sources[0].TrimEnd('\\'))) + "  →  " + j.Spec.Dest;
                prog.Value = j.State == JobState.Done ? 1 : j.WorkTotal > 0 ? (double)j.Work / j.WorkTotal : 0;
                prog.BarColor = j.Failed.Count > 0 ? t.Danger : j.State == JobState.Paused ? t.Warn : (Color?)null;
                double spd = j.State == JobState.Running ? Program.Speed(j) : 0;
                string l1 = I18n.F("파일 {0} / {1}{2} · {3} / {4}", j.DoneFiles.ToString("N0"), j.TotalFiles.ToString("N0"), j.ScanDone ? "" : "+", Kit.Size(j.DoneBytes), Kit.Size(j.TotalBytes));
                if (spd > 0) l1 += " · " + Kit.Size(spd) + "/s";
                if (j.State == JobState.Running && j.ScanDone && spd > 0) l1 += " · " + Program.Eta((j.WorkTotal - j.Work) / spd);
                l1 += " · " + I18n.F("걸린 시간 {0}", Dur(j.Elapsed.TotalSeconds));
                string l2 = "";
                if (j.SkippedFiles > 0) l2 += I18n.F("건너뜀 {0}개", j.SkippedFiles) + "   ";
                if (j.Renamed > 0) l2 += I18n.F("이름만 바꿈 {0}개", j.Renamed) + "   ";
                if (j.Failed.Count > 0) l2 += I18n.F("실패 {0}개", j.Failed.Count) + "   ";
                if (j.Spec.Verify) l2 += I18n.F("검증: {0}", Hashes.Name(j.Spec.HashKind)) + "   ";
                if (j.Message != null) l2 += j.Message;
                stats.Text = l1 + "\n" + l2.Trim();
                stats.ForeColor = j.Failed.Count > 0 ? t.Danger : t.Text;
                graph.Job = j; graph.Invalidate();
                cur.Text = j.Current != null ? j.Current : j.State == JobState.Done ? Summary(j) : j.State == JobState.Queued ? I18n.T("같은 디스크를 쓰는 앞 작업이 끝나면 시작합니다.") : "";
                plan.Text = j.Plan != null ? I18n.T("방식") + ": " + j.Plan : "";
                bool live = j.State == JobState.Running || j.State == JobState.Paused;
                bPR.Text = I18n.T(j.State == JobState.Paused ? "계속" : "일시정지"); bPR.Enabled = live;
                bCancel.Enabled = live || j.State == JobState.Queued;
                bHold.Visible = j.State == JobState.Queued; bHold.Text = I18n.T(j.Held ? "보류 풀기" : "보류");
                bRetry.Visible = !live && j.Failed.Any(f => f.Src != null);
                bFail.Enabled = j.Failed.Count > 0 || j.Notes.Count > 0;
                bRemove.Enabled = !live;
            }

            _refresh = () => { if (p.IsDisposed) return; Rows(); Detail(); };
            p.Controls.Add(det); p.Controls.Add(listHost); p.Controls.Add(bar);
            p.HandleCreated += (s, e) => { Lay(); _refresh(); };
            _tick?.Dispose();
            _tick = new Timer { Interval = 400 };
            _tick.Tick += (s, e) => { if (Page == "jobs" && !p.IsDisposed && (Jobs.Active.Any() || DevShot.On)) _refresh(); };
            _tick.Start();
            return p;
        }

        void ShowFailed(Job j)
        {
            var lines = j.Failed.Select(f => (f.Src ?? "") + "\t" + f.Error).Concat(j.Notes.Select(n => "·\t" + n)).ToList();
            TList l = null;
            int r = Dialogs.Custom(this, I18n.T("실패 · 알림 보기"), I18n.F("실패 {0}개 · 알림 {1}개", j.Failed.Count, j.Notes.Count), new[] { "닫기", "목록 복사" }, b =>
            {
                l = new TList { Width = T.Dpi(840), Height = T.Dpi(320), Sortable = true };
                l.Col("항목", 460).Col("내용", 360);
                l.SetRows(j.Failed.Select(f => new TRow(f, f.Src ?? "", f.Error ?? "")).Concat(j.Notes.Select(n => new TRow(null, "·", n))));
                b.Body.Controls.Add(l);
            }, 900);
            if (r == 1) try { Clipboard.SetText(string.Join(Environment.NewLine, lines)); } catch { }
        }

        // ═══════════ 새 작업 ═══════════
        void AddSources(string[] fs)
        {
            foreach (var f in fs) if (!_newSrc.Contains(f, StringComparer.OrdinalIgnoreCase)) _newSrc.Add(f);
            ShowPage("new");
        }

        // ═══════════ 자주 쓰는 짝 ═══════════
        void Pairs_(FlowLayoutPanel f)
        {
            var l = Pair.All; if (l.Count == 0) return; var c = new TCard("자주 쓰는 짝", "한 번 정해 두고 눌러서 시작"); foreach (var p0 in l)
            {
                var p = p0; void Run_(bool see) { try { var s = p.Spec(); if (see || s.Op == OpKind.Move && Kit.GetBool("mv.pairsee", true)) { PlanForm.Open(this, s, x => Start(x)); return; } s.Conflict = Conflict.Newer; Start(s); /* 대상이 더 새것이면 덮어쓰지 않음 */ } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialogs.Error(this, ex.Message); } }
                var tx = L.Text((p.Move ? "⇢ " : "→ ") + p.Name + "\n" + p.Src + (p.Inside ? "\\*" : "") + "  →  " + p.Dest, false, 430); var see = new TButton("먼저 보기…", BtnKind.Normal); see.Click += (s, e) => Run_(true); var go = new TButton(p.Move ? "이동" : "새것만 복사", BtnKind.Primary); go.Click += (s, e) => Run_(false); var ed = new TButton("고치기…", BtnKind.Ghost); ed.Click += (s, e) => { if (EditPair(p, false)) RefreshPage(); }; Full(c, L.Row(tx, see, go, ed));
            }
            f.Controls.Add(c);
        }
        /// <summary>짝 만들기 · 고치기 · 지우기 (짝만 지움, 파일은 그대로). 바뀌었으면 true</summary>
        bool EditPair(Pair p, bool add)
        {
            TInput n = null, a = null, d = null, ex = null; TSegment op = null; TCheck ins = null, vf = null; int r = Dialogs.Custom(this, add ? "짝으로 저장" : "짝 고치기", "", add ? new[] { "저장", "취소" } : new[] { "저장", "취소", "짝 지우기" }, b =>
            {
                n = new TInput(520) { Text = p.Name }; a = new TInput(520) { Text = p.Src }; d = new TInput(520) { Text = p.Dest }; ex = new TInput(420) { Text = p.Exclude }; op = new TSegment(I18n.T("복사"), I18n.T("이동")) { SelectedIndex = p.Move ? 1 : 0 }; ins = new TCheck("폴더 안의 것만 (폴더 자체는 그대로 둠)") { Checked = p.Inside }; vf = new TCheck("다 쓴 뒤 검증 (디스크에서 다시 읽어 해시 비교)") { Checked = p.Verify }; foreach (var (t, x) in new (string, Control)[] { ("이름", n), ("원본 폴더", a), ("대상 폴더", d), ("방식", op), ("빼고 복사할 이름 (예: *.tmp;node_modules)", ex) }) { b.Body.Controls.Add(L.Text(I18n.T(t), true)); b.Body.Controls.Add(x); } b.Body.Controls.Add(ins); b.Body.Controls.Add(vf);
            }, 600);
            var l = Pair.All; int at = add ? -1 : l.FindIndex(x => x.Name == p.Name && x.Src == p.Src && x.Dest == p.Dest && x.Move == p.Move); if (r == 2 && at >= 0) { l.RemoveAt(at); Pair.All = l; return true; } if (r != 0) return false; string s1, d1; try { s1 = Path.GetFullPath(a.Text.Trim().Trim('"')); d1 = Path.GetFullPath(d.Text.Trim().Trim('"')); } catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException) { Dialogs.Error(this, I18n.T("폴더 경로가 올바르지 않습니다.")); return false; }
            var q = new Pair { Name = n.Text.Trim().Length > 0 ? n.Text.Trim() : Path.GetFileName(s1.TrimEnd('\\')), Src = s1, Dest = d1, Move = op.SelectedIndex == 1, Inside = ins.Checked, Verify = vf.Checked, Exclude = ex.Text.Trim() }; if (at >= 0) l[at] = q; else l.Add(q); Pair.All = l; return true;
        }

        void BuildNew(FlowLayoutPanel f)
        {
            var t = T.Cur;
            Header(f, "새 작업", "복사 · 이동할 파일과 폴더를 고르고 대상 폴더를 정하세요. 이 창에 끌어다 놓아도 됩니다.");
            var c1 = new TCard("무엇을", I18n.F("{0}개 항목", _newSrc.Count));
            var list = new TList { Width = T.Dpi(760), Height = T.Dpi(170), Sortable = false };
            list.Col("이름", 260).Col("위치", 480);
            list.SetRows(_newSrc.Select(p => new TRow(p, Device.Leaf(p), Device.Is(p) ? I18n.T("휴대폰 · 기기") + " · " + p : Path.GetDirectoryName(p.TrimEnd('\\')) ?? "")));
            var bF = new TButton("파일 추가…", BtnKind.Normal, "");
            bF.Click += (s, e) =>
            {
                using (var d = new OpenFileDialog { Multiselect = true, Title = I18n.T("복사 · 이동할 파일") })
                    if (d.ShowDialog(this) == DialogResult.OK) AddSources(d.FileNames);
            };
            var bD = new TButton("폴더 추가…", BtnKind.Normal, "");
            bD.Click += (s, e) => { var p = FolderPicker.Pick(this, "복사 · 이동할 폴더", null); if (p != null) AddSources(new[] { p }); };
            var bP = new TButton("📱 휴대폰 · 기기에서…", BtnKind.Normal, "");
            bP.Click += (s, e) =>
            {
                var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
                m.Items.Add(I18n.T("파일 고르기 (사진 · 동영상 …)"), null, (o, a) => { try { var l = Device.PickFiles(this, "휴대폰 · 기기의 파일"); if (l != null && l.Count > 0) AddSources(l.ToArray()); } catch (Exception ex) { Dialogs.Error(this, ex.Message); } });
                m.Items.Add(I18n.T("폴더 고르기 (DCIM …)"), null, (o, a) => { try { var p = Device.PickFolder(this, "휴대폰 · 기기의 폴더", true); if (p != null) AddSources(new[] { p }); } catch (Exception ex) { Dialogs.Error(this, ex.Message); } });
                Late.Run(this, () => Late.Phones(), ph => { if (m.IsDisposed || !m.Visible) return; foreach (var d in ph) { var x = d; m.Items.Add(new ToolStripSeparator()); m.Items.Add("⚡ " + x.model + " · " + x.store + " (ADB)…", null, (o, a) => { var l = AdbBrowser.Pick(this, x.serial, x.model, x.path, true); if (l != null) AddSources(l.ToArray()); }); } });
                I18n.HookStrip(m);
                m.Show(bP, new Point(0, bP.Height));
            };
            var bX = new TButton("고른 것 빼기", BtnKind.Normal, "");
            bX.Click += (s, e) => { foreach (var r in list.SelectedRows) _newSrc.Remove((string)r.Tag); RefreshPage(); };
            var bC = new TButton("비우기", BtnKind.Ghost, "");
            bC.Click += (s, e) => { _newSrc.Clear(); RefreshPage(); };
            Full(c1, list); Full(c1, L.Row(bF, bD, bP, bX, bC));
            Pairs_(f); f.Controls.Add(c1);

            var c2 = new TCard("어디로");
            var box = new TInput(520); box.Box.Text = _newDest ?? ""; bool own = false;
            box.Box.TextChanged += (s, e) => { if (!own) _newDest = box.Box.Text; };
            var br = new TButton("찾아보기…", BtnKind.Normal, "");
            br.Click += (s, e) => { var p = FolderPicker.Pick(this, "대상 폴더 고르기", box.Box.Text); if (p != null) box.Box.Text = p; };
            Row(c2, "대상 폴더", L.Row(box, br));
            Row(c2, "USB · SD · 휴대폰", Dlg.Quick(this, p => box.Box.Text = p));
            var ej = new TCheck("다 끝나면 USB · SD 카드 안전하게 꺼내기 (대상이 이동식일 때)") { Checked = Prefs.Eject };
            ej.CheckedChanged += (s, e) => Prefs.Eject = ej.Checked;
            Full(c2, ej);
            var recent = Prefs.Recent.ToList();
            if (recent.Count > 0)
            {
                // 끊긴 네트워크 폴더는 있는지 보는 데 수십 초가 걸리기도 함 → 뒤에서
                var rr = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(T.Dpi(640), 0), MinimumSize = new Size(T.Dpi(40), T.Fh(34)), BackColor = TCard.CardFill };
                Late.Run(rr, () => { var ok = new List<string>(); foreach (var x in recent) if (Device.Is(x) || Directory.Exists(x)) { ok.Add(x); if (ok.Count == 6) break; } return ok; }, rec =>
                {
                if (_newDest == null && box.Box.TextLength == 0 && rec.FirstOrDefault(x => !Device.Is(x)) is string first) { own = true; box.Box.Text = first; own = false; }
                foreach (var d in rec) { string dd = d; var b = new TButton(Dlg.ShortName(d), BtnKind.Ghost, "") { Margin = new Padding(0, 0, T.Dpi(4), T.Dpi(4)) }; b.Click += (s, e) => box.Box.Text = dd; rr.Controls.Add(b); }
                });
                Row(c2, "최근", rr);
            }
            f.Controls.Add(c2);

            var c3 = new TCard("어떻게");
            var seg = new TSegment(I18n.T("복사"), I18n.T("이동")) { SelectedIndex = _newOp };
            seg.SelectedIndexChanged += (s, e) => _newOp = seg.SelectedIndex;
            var cf = new TCombo(420, Prefs.ConflictNames.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = (int)Prefs.Conflict };
            var vf = new TCheck("다 쓴 뒤 검증 (디스크에서 다시 읽어 해시 비교)") { Checked = Prefs.Verify };
            var mr = new TCheck("미러 — 대상을 원본과 똑같이 (원본에 없는 대상 항목은 휴지통으로, 복사에서만)");
            Row(c3, "방식", seg); Row(c3, "같은 이름이 있으면", cf); Full(c3, vf); Full(c3, mr);
            f.Controls.Add(c3);

            var go = new TButton("시작", BtnKind.Primary, "");
            go.Click += (s, e) =>
            {
                if (_newSrc.Count == 0) { Dialogs.Error(this, I18n.T("복사 · 이동할 파일이나 폴더를 넣으세요.")); return; }
                string d = Dlg.CheckDest(this, box.Box.Text);
                if (d == null) return;
                if (mr.Checked && seg.SelectedIndex == 1) { Dialogs.Error(this, I18n.T("미러는 복사에서만 쓸 수 있습니다.")); return; }
                if (mr.Checked && !Dialogs.Confirm(this, I18n.T("미러: 대상 폴더 안에서 원본에 없는 파일 · 폴더를 휴지통으로 보냅니다. 계속할까요?"), "미러 시작", "취소", true)) return;
                var spec = Prefs.Spec(seg.SelectedIndex == 1 ? OpKind.Move : OpKind.Copy, _newSrc, d);
                spec.Conflict = (Conflict)Math.Max(0, cf.SelectedIndex);
                spec.Verify = vf.Checked;
                if (mr.Checked) { if (Device.Is(d) || _newSrc.Any(Device.Is)) { Dialogs.Error(this, I18n.T("미러는 휴대폰 · 기기에서는 쓸 수 없습니다.")); return; } spec.Mirror = true; if (spec.Conflict == Conflict.Ask) spec.Conflict = Conflict.Changed; }
                spec.Eject = ej.Checked && Dlg.IsRemovable(d);
                Prefs.AddRecent(d);
                _newSrc.Clear();
                Start(spec);
            };
            var see = new TButton("먼저 보기…", BtnKind.Normal, "\uE7B3"); see.Click += (s, e) =>
            {
                if (_newSrc.Count == 0) { Dialogs.Error(this, I18n.T("복사 · 이동할 파일이나 폴더를 넣으세요.")); return; } string d = Dlg.CheckDest(this, box.Box.Text); if (d == null) return; if (Device.Is(d) || _newSrc.Any(Device.Is) || mr.Checked) { Dialogs.Info(this, I18n.T("먼저 보기는 PC 의 폴더 사이에서, 미러가 아닐 때 쓸 수 있습니다.")); return; }
                var spec = Prefs.Spec(seg.SelectedIndex == 1 ? OpKind.Move : OpKind.Copy, _newSrc, d); spec.Verify = vf.Checked; spec.Eject = ej.Checked && Dlg.IsRemovable(d); PlanForm.Open(this, spec, x => { Prefs.AddRecent(d); _newSrc.Clear(); Start(x); });
            };
            var keep = new TButton("짝으로 저장…", BtnKind.Ghost, "\uE734"); keep.Click += (s, e) => { if (_newSrc.Count != 1 || Device.Is(_newSrc[0]) || !Directory.Exists(_newSrc[0]) || box.Box.Text.Trim().Length < 3 || Device.Is(box.Box.Text)) { Dialogs.Info(this, I18n.T("폴더 하나와 대상 폴더를 정한 뒤에 저장할 수 있습니다.")); return; } if (EditPair(new Pair { Name = Path.GetFileName(_newSrc[0].TrimEnd('\\')), Src = _newSrc[0], Dest = box.Box.Text.Trim(), Move = seg.SelectedIndex == 1, Verify = vf.Checked }, true)) RefreshPage(); };
            var row = L.Row(go, see, keep, L.Text(I18n.T("같은 디스크를 쓰는 작업이 이미 있으면 대기열에서 차례를 기다립니다."), true, 560));
            f.Controls.Add(row);
        }

        // ═══════════ 설정 ═══════════
        public static string StartText() => Modes.Start == "ask" ? I18n.T("켤 때마다 묻기") : Modes.Start == "last" ? I18n.T("마지막에 쓰던 모드로") : (Modes.Of(Modes.Start) ?? Modes.Command).Name;
        /// <summary>켤 때 들어갈 모드 고르기 (설정 · 처음 설정)</summary>
        public static TCard ModeCard_(bool shot)
        {
            var c = new TCard("모드", "켤 때 들어갈 곳"); var row = PicCard.Flow(c, Modes.All.Select(m => (PicCard)new ModeCard(m)).ToArray()); var last = new TCheck("마지막에 쓰던 모드로 시작", true, "start"); var ask = new TCheck("켤 때마다 묻기", true, "start"); bool own = false; void Show_() { own = true; foreach (ModeCard m in row.Controls) m.On = Modes.Start == m.M.Id; last.Checked = Modes.Start == "last"; ask.Checked = Modes.Start == "ask"; own = false; }
            foreach (ModeCard k in row.Controls) { k.Click += (s, e) => { if (shot) return; Modes.Start = k.M.Id; Show_(); }; } last.CheckedChanged += (s, e) => { if (!own && !shot && last.Checked) { Modes.Start = "last"; Show_(); } }; ask.CheckedChanged += (s, e) => { if (!own && !shot && ask.Checked) { Modes.Start = "ask"; Show_(); } }; Show_();
            var lk = new TCheck("시작 메뉴에 모드마다 따로 넣기 (작업 표시줄에서도 아이콘이 따로)") { Checked = Modes.Shortcuts }; lk.CheckedChanged += (s, e) => { if (shot) return; Modes.Shortcuts = lk.Checked; if (Cur != null) Modes.Identify(Cur, Modes.Now); }; Full(c, row); Full(c, L.Row(last, ask)); Full(c, lk); var ds = Modes.All.Select(m => { var d = new TCheck(m.Name) { Checked = !shot && Modes.DeskLink(m) }; d.CheckedChanged += (s, e) => { if (!shot) Modes.SetDesk(m, d.Checked); }; return (Control)d; }).ToArray(); Row(c, "바탕 화면 바로 가기", L.Row(ds)); return c;
        }
        void BuildMore(FlowLayoutPanel f)
        {
            f.Controls.Add(ModeCard_(DevShot.On)); f.Controls.Add(FindCards.Hot(this, RefreshPage)); f.Controls.Add(AutoStart.Card(this)); var ix = new TCard("찾기 색인", "드라이브 · 제외할 것 · 색인 서비스 · Everything 에서 옮겨 오기"); var ib = new TButton("색인 설정…", BtnKind.Normal, "\uE713"); ib.Click += (s, e) => IndexForm.Open(this); Full(ix, L.Row(ib, L.Text(Hub.I == null ? I18n.T("찾기를 처음 쓸 때 색인을 만듭니다.") : I18n.F("색인 {0}개", Hub.I.X.Alive.ToString("N0")), true, 520))); f.Controls.Add(ix);
            var su = new TCard("처음 설정", "처음 실행할 때 본 설정 마법사를 다시 엽니다");
            var sb = new TButton("처음 설정 다시…", BtnKind.Normal, "");
            sb.Click += (s, e) => BeginInvoke(new Action(() => SetupWizard.Open(this, RefreshPage)));
            Full(su, L.Row(sb, L.Text(I18n.T("모양 · 탐색기 연결 · 복사 방식 · 실험실을 한 단계씩 (건너뛰어도 됨)"), true, 620)));
            f.Controls.Add(su);

            var c = new TCard("탐색기 연결", "현재 사용자에게만 등록합니다 (관리자 권한 필요 없음)");
            var m = new TCheck("오른쪽 클릭 메뉴 (SwiftHaul › 복사할 곳 · 이동할 곳 · 여기에 붙여넣기)") { Checked = Shell.MenuOn };
            var st = new TCheck("보내기 메뉴에 SwiftHaul") { Checked = Shell.SendToOn };
            var rd = new TCheck("오른쪽 단추로 끌어 놓으면 'SwiftHaul 로 여기에 복사 · 이동' 메뉴") { Checked = Shell.DllOn, Enabled = Shell.DllAvailable };
            var dd = new TCheck("끌어서 놓기를 SwiftHaul 이 맡기 (탐색기 복사 · 이동 대신)") { Checked = Shell.DragDefaultOn, Enabled = Shell.DllAvailable };
            m.CheckedChanged += (s, e) => Shell.PrefMenu = m.Checked;
            st.CheckedChanged += (s, e) => Shell.PrefSendTo = st.Checked;
            rd.CheckedChanged += (s, e) => { if (!rd.Checked && dd.Checked) dd.Checked = false; Shell.PrefDll = rd.Checked; };
            dd.CheckedChanged += (s, e) =>
            {
                if (dd.Checked == Shell.PrefDragDefault) return;
                if (dd.Checked && !Dialogs.Confirm(this, I18n.T("탐색기에서 파일을 끌어 다른 폴더에 놓으면 탐색기 대신 SwiftHaul 이 복사 · 이동합니다 (Shift = 이동, Ctrl = 복사 규칙은 같음).\n\n알아 둘 점: 탐색기 안에서만 동작하고, 압축 파일 안 · 휴대폰 · 클라우드 같은 특수 폴더는 탐색기가 그대로 처리합니다. 바로 가기 만들기(Alt)도 그대로입니다. 문제가 생기면 이 항목을 끄면 즉시 원래대로 돌아갑니다."), "켜기", "취소", true, I18n.T("끌어서 놓기 대체"))) { dd.Checked = false; return; }
                Shell.PrefDragDefault = dd.Checked;
                if (dd.Checked && !rd.Checked) rd.Checked = true;
            };
            Full(c, m); Full(c, st); Full(c, rd); Full(c, dd);
            if (Win11Menu.Supported)
            {
                var w11 = new TCheck("Windows 11 첫 오른쪽 클릭 메뉴에도 SwiftHaul ('더 많은 옵션 표시' 없이)") { Checked = Win11Menu.Pref && Win11Menu.Trusted };
                w11.CheckedChanged += (s, e) =>
                {
                    if (w11.Checked == (Win11Menu.Pref && Win11Menu.Trusted)) return;
                    if (w11.Checked && !Win11Menu.Trusted && !Dialogs.Confirm(this, I18n.T("Windows 11 첫 메뉴에 넣으려면 SwiftHaul 메뉴 패키지의 서명 인증서(공개 키)를 이 PC 가 믿도록 한 번 등록해야 합니다. 관리자 권한(UAC)을 한 번 묻습니다. 끄면 패키지를 지웁니다."), "계속", "취소")) { w11.Checked = false; return; }
                    var err = Win11Menu.Apply(w11.Checked, true);
                    Kit.Set("shell.win11", w11.Checked);
                    if (err != null) { Dialogs.Error(this, err); w11.Checked = false; }
                };
                Full(c, w11);
            }
            Full(c, Sub(Shell.DllAvailable ? "Windows 11 에서는 오른쪽 클릭 → '더 많은 옵션 표시' 안에 나타납니다. 끌어서 놓기 대체는 기본으로 꺼져 있습니다." : "끌기 메뉴 · 끌어서 놓기 대체는 64비트 Windows 의 설치 판에서 쓸 수 있습니다 (MapNowShell.dll)."));
            f.Controls.Add(c);

            var ac2 = new TCard("휴대폰 (ADB)", "USB 디버깅을 켠 안드로이드 기기는 MTP 대신 ADB 로 — 작은 파일이 많을수록 훨씬 빠릅니다");
            var au = new TCheck("휴대폰 · 휴대용 게임기는 가능하면 ADB 로 (USB 디버깅을 켜고 이 PC 를 허용한 경우)") { Checked = Adb.Pref };
            au.CheckedChanged += (s, e) => Adb.Pref = au.Checked;
            var stOpts = new[] { 1, 2, 4, 6, 8, 12, 16 };
            var sc = new TCombo(200, stOpts.Select(n => (object)I18n.F("{0}줄", n)).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(stOpts, Adb.Streams)) };
            sc.SelectedIndexChanged += (s, e) => Adb.Streams = stOpts[sc.SelectedIndex];
            Full(ac2, au); Row(ac2, "동시에 보내는 줄", sc);
            var adbNow = Sub(Adb.Exe == null ? I18n.T("adb 를 찾지 못했습니다 — Android SDK Platform-Tools 를 설치하면 씁니다 (없으면 MTP 로).") : I18n.F("adb: {0}", App.Test.Length > 0 ? "adb.exe" : Adb.Exe) + "\n" + I18n.T("휴대폰을 찾는 중…")); Full(ac2, adbNow);
            if (Adb.Exe != null || App.Test.Length > 0) Late.Run(adbNow, () => Adb.Devices(), ds => adbNow.Text = I18n.F("adb: {0}", App.Test.Length > 0 ? "adb.exe" : Adb.Exe) + "\n" + (ds.Count == 0 ? I18n.T("연결된 기기 없음 (USB 디버깅을 켜고 '이 컴퓨터 허용')") : string.Join("   ", ds.Select(d => "📱 " + d.ToString()))));
            Full(ac2, Sub(I18n.T("안드로이드는 SD 카드에 파일을 하나 만들 때마다 미디어 처리를 기다려 한 줄로는 매우 느립니다. 여러 줄로 동시에 보내 그 기다림을 겹칩니다 (SD 카드에 작은 파일 5,000개: adb push 약 33분 → SwiftHaul 8줄 2분).")));
            f.Controls.Add(ac2);

            var fc = new TCard("파일 화면", "두 창 파일 관리자 — 자세한 것은 파일 화면에서 Ctrl+Shift+P (명령 찾기)");
            TCheck FC(string text, string key, bool def) { var c0 = new TCheck(text) { Checked = Kit.GetBool(key, def) }; c0.CheckedChanged += (s, e) => Kit.Set(key, c0.Checked); return c0; }
            FmState.Load(); var lay = new TSegment(I18n.T("두 창"), I18n.T("한 창 + 폴더 나무")) { SelectedIndex = FmState.One ? 1 : 0 }; lay.SelectedIndexChanged += (s, e) => { FmState.One = lay.SelectedIndex == 1; FmState.Dual = !FmState.One; FmState.Save(); }; Row(fc, "배치", lay);
            // 다른 프로그램이 여는 폴더 · Win+E (꺼진 것이 기본, 끄면 앞의 값으로 돌아감)
            { var why = FolderHandler.Why; var fh = new TCheck(Modes.Fill(I18n.T("다른 프로그램이 폴더를 열 때 {C} 로"))) { Checked = FolderHandler.FoldersOn, Enabled = why == null }; var we = new TCheck(Modes.Fill(I18n.T("Win+E 를 누르면 {C} 로"))) { Checked = FolderHandler.WinEOn, Enabled = why == null }; void Sw(TCheck c, Action<bool> set) { bool own = false; c.CheckedChanged += (s, e) => { if (own || DevShot.On) return; try { set(c.Checked); } catch (Exception ex) { own = true; c.Checked = !c.Checked; own = false; Dialogs.Error(this, ex.Message); } }; } Sw(fh, on => FolderHandler.SetFolders(on, Kit.ExePath)); Sw(we, on => FolderHandler.SetWinE(on, Kit.ExePath)); Full(fc, L.Stack(fh, we)); Full(fc, KitForm.Sub(why ?? Modes.Fill(I18n.T("내 계정에만 적용됩니다. 탐색기 안에서 폴더를 두 번 눌러도 {C} 로 열립니다. 끄거나 앱을 지우면 앞의 설정으로 돌아가고, 탐색기 자체는 바꾸지 않습니다.")))); }
            Full(fc, L.Stack(FC("폴더마다 보기 · 정렬 · 묶기를 기억", "fm.perfolder", true), FC("지울 때 묻기 (휴지통)", "fm.askdel", true), FC("끌어 놓을 때 묻기", "fm.dropask", true), FC("압축 파일을 폴더처럼 열기", "fm.arcenter", true), FC("폴더를 먼저", "fm.dirsfirst", true), FC("폴더 크기를 자동으로 재기 (큰 폴더에서는 디스크를 계속 읽음)", "fm.autosize", false), FC("고치기에서 저장할 때 .bak 남기기", "fm.bak", false)));
            var ed = new TInput(360); ed.Text = Kit.Get("fm.editor", ""); ed.Box.TextChanged += (s, e) => Kit.Set("fm.editor", ed.Text.Trim().Trim('"')); var eb = new TButton("찾아보기…"); eb.Click += (s, e) => { using (var od = new OpenFileDialog { Filter = "*.exe|*.exe" }) if (od.ShowDialog(this) == DialogResult.OK) ed.Text = od.FileName; };
            Full(fc, L.Row(L.Text(I18n.T("다른 편집기 (비우면 안의 것)")), ed, eb)); f.Controls.Add(fc);

            var dc = new TCard("기본값", "탐색기 메뉴 · 끌어서 놓기 · 새 작업에서 씁니다");
            var cf = new TCombo(420, Prefs.ConflictNames.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = (int)Prefs.Conflict };
            cf.SelectedIndexChanged += (s, e) => Prefs.Conflict = (Conflict)cf.SelectedIndex;
            var vf = new TCheck("다 쓴 뒤 검증 (디스크에서 다시 읽어 해시 비교 — 시간이 더 걸림)") { Checked = Prefs.Verify };
            vf.CheckedChanged += (s, e) => Prefs.Verify = vf.Checked;
            var hk = new TCombo(200, "xxHash64", "CRC32") { SelectedIndex = Prefs.Hash == "crc32" ? 1 : 0 };
            hk.SelectedIndexChanged += (s, e) => Prefs.Hash = hk.SelectedIndex == 1 ? "crc32" : "xxhash";
            var tm = new TCheck("만든 · 수정한 · 접근한 시간 보존") { Checked = Prefs.Times }; tm.CheckedChanged += (s, e) => Prefs.Times = tm.Checked;
            var at = new TCheck("속성 보존 (읽기 전용 · 숨김 · 시스템)") { Checked = Prefs.Attrs }; at.CheckedChanged += (s, e) => Prefs.Attrs = at.Checked;
            var ad = new TCheck("추가 데이터 흐름(ADS, 예: 인터넷에서 받은 표시) 보존") { Checked = Prefs.Streams }; ad.CheckedChanged += (s, e) => Prefs.Streams = ad.Checked;
            var ac = new TCheck("권한(ACL) 복사 — 대상 폴더의 권한 대신 원본 권한을 그대로") { Checked = Prefs.Acl }; ac.CheckedChanged += (s, e) => Prefs.Acl = ac.Checked;
            Row(dc, "같은 이름이 있으면", cf); Full(dc, vf); Row(dc, "검증 해시", hk); Full(dc, tm); Full(dc, at); Full(dc, ad); Full(dc, ac);
            f.Controls.Add(dc);

            var pc = new TCard("성능", "기본은 자동 — 디스크 종류를 보고 정합니다");
            var thOpts = new[] { 0, 1, 2, 4, 8, 16, 32 };
            var th = new TCombo(200, thOpts.Select(n => (object)(n == 0 ? I18n.T("자동") : I18n.F("{0}개", n))).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(thOpts, Prefs.Threads)) };
            th.SelectedIndexChanged += (s, e) => Prefs.Threads = thOpts[th.SelectedIndex];
            var bfOpts = new[] { 0, 1, 4, 8, 16, 32, 64, 128 };
            var bf = new TCombo(200, bfOpts.Select(n => (object)(n == 0 ? I18n.T("자동") : n + " MB")).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(bfOpts, Prefs.BufMB)) };
            bf.SelectedIndexChanged += (s, e) => Prefs.BufMB = bfOpts[bf.SelectedIndex];
            var nbKeys = new[] { "auto", "on", "off" };
            var nb = new TCombo(300, I18n.T("자동 (로컬 디스크는 켬)"), I18n.T("항상 켬"), I18n.T("끔 (Windows 캐시 사용)")) { SelectedIndex = Math.Max(0, Array.IndexOf(nbKeys, Prefs.NoBuf)) };
            nb.SelectedIndexChanged += (s, e) => Prefs.NoBuf = nbKeys[nb.SelectedIndex];
            var q = new TCheck("같은 디스크를 쓰는 작업은 차례로 (다른 디스크끼리는 동시에)") { Checked = Jobs.QueueSameDisk };
            q.CheckedChanged += (s, e) => Jobs.QueueSameDisk = q.Checked;
            Row(pc, "작은 파일 동시 처리", th); Row(pc, "큰 파일 버퍼", bf); Row(pc, "무버퍼 입출력", nb); Full(pc, q);
            var disks = Sub(I18n.T("이 PC 의 디스크") + ": …"); Full(pc, disks); Late.Run(disks, () => string.Join("   ", DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => d.Name.TrimEnd('\\') + " " + KindName(Native.Volume(d.RootDirectory.FullName).Kind))), x => disks.Text = I18n.T("이 PC 의 디스크") + ": " + x);
            Full(pc, Sub(I18n.T("SSD 끼리는 작은 파일을 여러 개 동시에, HDD 는 하나씩 큰 덩어리로, 같은 HDD 안에서는 읽기 · 쓰기를 64 MB 씩 번갈아 합니다. 큰 파일(8 MB 이상)은 무버퍼로 읽는 스레드와 쓰는 스레드가 동시에 일합니다.")));
            f.Controls.Add(pc);

            var nc = new TCard("다 끝나면");
            var nt = new TCheck("알림 띄우기 (SwiftHaul 창이 앞에 없을 때)") { Checked = Prefs.Notify }; nt.CheckedChanged += (s, e) => Prefs.Notify = nt.Checked;
            var sd = new TCheck("소리 내기") { Checked = Prefs.Sound }; sd.CheckedChanged += (s, e) => Prefs.Sound = sd.Checked;
            Full(nc, nt); Full(nc, sd); Full(nc, Sub("절전 · PC 끄기 · SwiftHaul 닫기는 '작업' 화면 위쪽의 '다 끝나면' 에서 이번만 고릅니다."));
            f.Controls.Add(nc);

            var lab = new TCard("실험실", Labs.Warning);
            foreach (var lb in Labs.All)
            {
                var it = lb;
                var cb = new TCheck("🧪 " + I18n.T(it.Name)) { Checked = Labs.On(it.Id) };
                cb.CheckedChanged += (s, e) =>
                {
                    if (cb.Checked == Labs.On(it.Id)) return;
                    if (cb.Checked && it.Risky && !Dialogs.Confirm(this, I18n.T(it.Desc) + "\n\n" + I18n.T(Labs.Warning), "켜기", "취소", true, "🧪 " + I18n.T(it.Name))) { cb.Checked = false; return; }
                    Labs.Set(it.Id, cb.Checked);
                };
                Full(lab, L.Stack(cb, L.Text(I18n.T(it.Desc), true, 860)));
                if (it.Id == "limit")
                {
                    var lim = new TNumber(1, 10000) { };
                    lim.Box.Text = Labs.LimitMBps.ToString();
                    lim.Box.Leave += (s, e) => { if (int.TryParse(lim.Box.Text, out int v) && v > 0) Labs.LimitMBps = v; else lim.Box.Text = Labs.LimitMBps.ToString(); };
                    Full(lab, L.Row(L.Text(I18n.T("최대 속도 (MB/s)"), true), lim));
                }
            }
            var undo = new TButton("모두 끄기", BtnKind.Normal, "");
            undo.Click += (s, e) => { foreach (var x in Labs.All) Labs.Set(x.Id, false); RefreshPage(); };
            Full(lab, L.Row(undo, L.Text(I18n.T("실험 기능을 모두 끕니다 (시스템 설정은 바꾸지 않음)"), true, 640)));
            f.Controls.Add(lab);
        }

        public static string KindName(Native.Kind k) => k == Native.Kind.Ssd ? "SSD" : k == Native.Kind.Hdd ? "HDD" : k == Native.Kind.Network ? I18n.T("네트워크") : k == Native.Kind.Removable ? I18n.T("이동식") : "?";

        // DevShot 용 가짜 작업 (실제 파일을 건드리지 않음)
        public static void Demo()
        {
            Jobs.All.Clear();
            var rnd = new Random(3);
            Job Make(OpKind op, string src, string dst, JobState st, long files, long bytes, double frac, double mbps, int failed = 0)
            {
                var j = new Job(new JobSpec { Op = op, Sources = { src }, Dest = dst, Verify = op == OpKind.Copy && st == JobState.Running });
                j.State = st; j.ScanDone = true; j.FakeElapsed = TimeSpan.FromSeconds(bytes * frac / (mbps > 0 ? mbps : 900) / 1048576.0 + 0.5); j.TotalFiles = files; j.TotalBytes = bytes;
                j.DoneFiles = (long)(files * frac); j.DoneBytes = j.CopiedBytes = (long)(bytes * frac); j.Work = (long)(j.WorkTotal * frac);
                j.Plan = I18n.T("SSD → SSD · 작업자 16 · 큰 파일 동시 2 · 버퍼 32MB×4 · 무버퍼");
                for (int i = 0; i < 160; i++) j.Speeds.Add(mbps * 1048576 * (0.82 + 0.18 * Math.Sin(i / 9.0) + rnd.NextDouble() * 0.08));
                for (int i = 0; i < failed; i++) j.Failed.Add(new FileItem { Src = src + @"\잠긴 파일 " + (i + 1) + ".pst", Error = I18n.T("다른 프로세스가 파일을 사용 중이기 때문에 프로세스가 액세스 할 수 없습니다.") });
                if (st == JobState.Running) j.Current = src + @"\2026\12\IMG_4821.CR3";
                Jobs.All.Add(j);
                return j;
            }
            Make(OpKind.Copy, @"D:\사진\2026", @"E:\백업\사진", JobState.Done, 18_402, 96_400_000_000, 1, 1480, 0);
            _sel = Make(OpKind.Copy, @"D:\프로젝트", @"F:\백업", JobState.Running, 31_877, 41_300_000_000, 0.62, 2210);
            Make(OpKind.Move, @"D:\다운로드\영상", @"E:\영상", JobState.Queued, 42, 61_000_000_000, 0, 0);
            Make(OpKind.Copy, @"\\NAS\공유\문서", @"D:\문서", JobState.Failed, 2_310, 3_100_000_000, 1, 108, 2);
        }
    }
}

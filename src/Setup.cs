// 처음 실행 설정 마법사: 모양 → 탐색기 · 업데이트 → 복사 방식 → 실험실 → 준비 완료
// 값은 고르는 즉시 설정에 저장 (설정 페이지와 같은 키 · 같은 동작). 아무것도 안 바꾸고 넘어가면 동작이 바뀌지 않는다.
// 열자마자 '본 것' 으로 표시 (setup.done) → 중간에 닫아도, 업데이트 뒤에도 다시 뜨지 않음. 설정 › 처음 설정 다시 로 언제든 다시 연다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;
using MapNow.Find;

namespace MapNow
{
    sealed class SetupWizard : ThemedForm
    {
        public static readonly string[] Steps = { "모양", "모드", "어디서든 찾기", "탐색기 · 업데이트", "복사 방식", "실험실", "준비 완료" };
        static readonly string[] Descs =
        {
            "SwiftHaul 에 오신 것을 환영합니다. 몇 가지만 정하면 바로 쓸 수 있습니다 — 아무것도 바꾸지 않고 넘어가면 지금 기본값 그대로입니다.",
            "SwiftHaul 은 세 가지 모드로 쓸 수 있습니다. 켤 때 들어갈 모드를 고르세요 — 창 위쪽 단추로 언제든 바꿉니다.",
            "단축키를 누르면 어떤 프로그램을 쓰는 중에도 바로 파일을 찾습니다. 원하지 않으면 그대로 넘어가세요.",
            "탐색기 오른쪽 클릭 메뉴 · 보내기 · 끌기 메뉴, 그리고 자동 업데이트",
            "탐색기 메뉴 · 끌어서 놓기 · 새 작업에서 쓰는 기본값",
            Labs.Warning,
            "다 됐습니다. 고른 내용은 설정에서 언제든 바꿀 수 있습니다.",
        };

        /// <summary>처음 설정을 이미 봤는지 (설정 파일의 완료 표시)</summary>
        public static bool Done => Kit.GetBool("setup.done", false);

        /// <summary>이 기능이 생기기 전부터 쓰던 사람: 설정에 흔적이 있으면 이미 본 것으로 (업데이트 뒤에 뜨지 않게)</summary>
        public static void MarkExistingUser()
        {
            if (Done) return;
            if (new[] { "update.last", "theme", "lang", "conflict", "verify", "shell.menu", "recent.dest" }.Any(k => Kit.GetRaw(k) != null))
                Kit.Set("setup.done", true);
        }

        int _step;
        /// <summary>테마 · 언어를 바꿔 같은 단계를 새 창으로 다시 그려야 함 (-1 = 아님)</summary>
        public int RestartAt = -1;
        readonly bool _shot;
        readonly Panel _host;
        readonly Label _no, _title, _desc;
        readonly TProgress _bar;
        readonly TButton _skip, _back, _next;

        public SetupWizard(int step, bool shot = false)
        {
            _step = Math.Max(0, Math.Min(Steps.Length - 1, step));
            _shot = shot;
            T.DpiScale = T.FormScale(this);
            var t = T.Cur;
            Text = I18n.T("SwiftHaul 처음 설정");
            ShowMinMax = false;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { }
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(T.Dpi(780), wa.Width - 40), Math.Min(T.Dpi(640), wa.Height - 40));
            MinimumSize = new Size(Math.Min(T.Dpi(620), wa.Width - 40), Math.Min(T.Dpi(480), wa.Height - 40));

            // ── 머리: n / 6 · 제목 · 설명 · 진행 막대 ──
            var head = new Panel { Dock = DockStyle.Top, Height = T.Fh(116), BackColor = t.Window };
            _no = new Label { AutoSize = true, Font = t.Small, ForeColor = t.Accent, BackColor = Color.Transparent, Location = new Point(T.Dpi(28), T.Dpi(8)) };
            _title = new Label { AutoSize = true, Font = t.Header, ForeColor = t.Text, BackColor = Color.Transparent, Location = new Point(T.Dpi(28), T.Fh(28)) };
            _desc = new Label { AutoSize = false, AutoEllipsis = true, ForeColor = t.SubText, BackColor = Color.Transparent, Location = new Point(T.Dpi(28), T.Fh(64)), Height = T.Fh(40) };
            _bar = new TProgress(100) { Location = new Point(T.Dpi(28), T.Fh(106)) };
            head.Controls.AddRange(new Control[] { _no, _title, _desc, _bar });
            head.Resize += (s, e) => { _bar.Width = head.Width - T.Dpi(56); _desc.Width = head.Width - T.Dpi(56); };

            // ── 바닥: 모두 건너뛰기 · 이전 · 다음 ──
            var foot = new Panel { Dock = DockStyle.Bottom, Height = T.Fh(64), BackColor = Kit.Mix(t.Window, t.Surface, 0.5) };
            _skip = new TButton("모두 건너뛰기", BtnKind.Ghost, "");
            _back = new TButton("이전", BtnKind.Normal, "");
            _next = new TButton("다음", BtnKind.Primary, "");
            foot.Controls.AddRange(new Control[] { _skip, _back, _next });
            foot.Resize += (s, e) => LayoutFoot(foot);
            _skip.Click += (s, e) => Go(Steps.Length - 1);
            _back.Click += (s, e) => Go(_step - 1);
            _next.Click += (s, e) => Next();

            _host = new Panel { Dock = DockStyle.Fill, BackColor = t.Window };
            Controls.Add(_host); Controls.Add(foot); Controls.Add(head);
            Build();
            Shown += (s, e) => LayoutFoot(foot);
        }

        void LayoutFoot(Panel foot)
        {
            int pad = T.Dpi(28);
            _next.Location = new Point(foot.Width - pad - _next.Width, (foot.Height - _next.Height) / 2);
            _back.Location = new Point(_next.Left - T.Dpi(8) - _back.Width, _next.Top);
            _skip.Location = new Point(pad, (foot.Height - _skip.Height) / 2);
        }

        void Next() { if (_step >= Steps.Length - 1) { DialogResult = DialogResult.OK; Close(); } else Go(_step + 1); }

        void Go(int step)
        {
            if (step < 0 || step >= Steps.Length) return;
            _step = step;
            NoFlicker.Freeze(_host, Build);
        }

        void Build()
        {
            _host.SuspendLayout();
            foreach (Control c in _host.Controls.Cast<Control>().ToArray()) { _host.Controls.Remove(c); c.Dispose(); }
            _no.Text = I18n.F("{0} / {1} 단계", _step + 1, Steps.Length);
            _title.Text = Steps[_step];
            _desc.Text = Descs[_step];
            _bar.Value = (_step + 1) / (double)Steps.Length;
            _back.Visible = _step > 0;
            _skip.Visible = _step < Steps.Length - 1;
            _next.Text = _step == Steps.Length - 1 ? "시작하기" : "다음";
            Action<FlowLayoutPanel> b;
            switch (_step)
            {
                case 0: b = BuildLook; break;
                case 1: b = BuildMode; break;
                case 2: b = BuildHot; break;
                case 3: b = BuildShell; break;
                case 4: b = BuildCopy; break;
                case 5: b = BuildLabs; break;
                default: b = BuildDone; break;
            }
            var page = KitForm.CardHost(b);
            _host.Controls.Add(page);
            _host.ResumeLayout(true);
            if (page.Tag is Action relayout) relayout();
            if (_next.Parent is Panel foot) LayoutFoot(foot);
        }

        // 키보드: Enter · Alt+→ 다음, Alt+← 이전, Esc 닫기 (닫아도 '본 것')
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            if (keyData == (Keys.Alt | Keys.Right) || keyData == Keys.PageDown) { Next(); return true; }
            if (keyData == (Keys.Alt | Keys.Left) || keyData == Keys.PageUp) { Go(_step - 1); return true; }
            if (keyData == Keys.Enter && !(ActiveControl is TCombo)) { Next(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>테마 · 언어: 바로 적용하고 이 단계를 새 창으로 다시 그림</summary>
        void Restart()
        {
            if (_shot) return;
            I18n.Init(Kit.Get("lang", "auto"));
            Kit.ApplyTheme();
            RestartAt = _step;
            Close();
        }

        // ── ① 모양 ──
        void BuildLook(FlowLayoutPanel f)
        {
            var c = new TCard("화면 · 언어");
            var choices = Kit.ThemeChoices;
            var th = new TCombo(260, choices.Select(k => (object)I18n.T(Kit.ThemeLabel(k))).ToArray());
            th.SelectedIndex = Math.Max(0, Array.IndexOf(choices, Kit.Get("theme", "auto")));
            th.SelectedIndexChanged += (s, e) => { Kit.Set("theme", choices[th.SelectedIndex] == "auto" ? null : choices[th.SelectedIndex]); Restart(); };
            var langs = new[] { "auto", "ko", "en" };
            var lg = new TCombo(260, I18n.T("자동 (Windows 언어)"), "한국어", "English");
            lg.SelectedIndex = Math.Max(0, Array.IndexOf(langs, Kit.Get("lang", "auto")));
            lg.SelectedIndexChanged += (s, e) => { Kit.Set("lang", langs[lg.SelectedIndex] == "auto" ? null : langs[lg.SelectedIndex]); Restart(); };
            KitForm.Row(c, "테마", th);
            KitForm.Row(c, "언어", lg);
            KitForm.Full(c, KitForm.Sub("기본은 '자동' — Windows 의 밝은/어두운 모드와 표시 언어를 따라갑니다. 바꾸면 바로 적용됩니다."));
            f.Controls.Add(c);

            var k = new TCard("조작");
            KitForm.Full(k, KitForm.Sub("Enter · Alt+→ 다음   ·   Alt+← 이전   ·   Esc 닫기 (닫아도 다시 뜨지 않음)\n언제든 '모두 건너뛰기' 를 누르면 지금 기본값 그대로 시작합니다."));
            f.Controls.Add(k);
        }

        // ── ② 모드 ──
        void BuildMode(FlowLayoutPanel f)
        {
            if (!_shot) Modes.Asked = true; f.Controls.Add(MainForm.ModeCard_(_shot));
        }
        // ── ③ 어디서든 찾기 ──
        void BuildHot(FlowLayoutPanel f)
        {
            f.Controls.Add(FindCards.Hot(this, null)); var c = new TCard("Windows 와 함께 시작", "단축키는 SwiftHaul 이 켜져 있을 때만 됩니다"); AutoState st = null; try { st = _shot ? new AutoState() : AutoStart.Read(); } catch { st = new AutoState(); } var k = new TCheck("로그인하면 창 없이 알림 영역에서 기다리기 (기본 꺼짐)") { Checked = st.Mode != "off" }; bool own = false; if (!_shot) k.CheckedChanged += (s, e) => { if (own) return; if (AutoStart.Set(k.Checked ? "normal" : "off", 0, false, false, false, out var err) != 0) { own = true; k.Checked = !k.Checked; own = false; Dialogs.Error(this, err); } }; KitForm.Full(c, k); f.Controls.Add(c);
            var i = new TCard("색인"); KitForm.Full(i, KitForm.Sub("찾기를 처음 쓸 때 PC 안의 드라이브를 한 번 훑어 이름을 모읍니다. 찾기 화면 › 색인 › '색인할 드라이브 · 제외 · 서비스' 에서 색인 서비스를 켜면 몇 초로 줄고, 드라이브와 제외할 폴더도 고를 수 있습니다.")); f.Controls.Add(i);
        }

        // ── ④ 탐색기 · 업데이트 ──
        void BuildShell(FlowLayoutPanel f)
        {
            var c = new TCard("탐색기 연결", "현재 사용자에게만 등록합니다 (관리자 권한 필요 없음)");
            var m = new TCheck("오른쪽 클릭 메뉴 (SwiftHaul › 복사할 곳 · 이동할 곳 · 여기에 붙여넣기)") { Checked = Shell.MenuOn };
            var st = new TCheck("보내기 메뉴에 SwiftHaul") { Checked = Shell.SendToOn };
            var rd = new TCheck("오른쪽 단추로 끌어 놓으면 'SwiftHaul 로 여기에 복사 · 이동' 메뉴") { Checked = Shell.DllOn, Enabled = Shell.DllAvailable };
            var dd = new TCheck("끌어서 놓기를 SwiftHaul 이 맡기 (기본 꺼짐)") { Checked = Shell.DragDefaultOn, Enabled = Shell.DllAvailable };
            if (!_shot)
            {
                m.CheckedChanged += (s, e) => Shell.PrefMenu = m.Checked;
                st.CheckedChanged += (s, e) => Shell.PrefSendTo = st.Checked;
                rd.CheckedChanged += (s, e) => { if (!rd.Checked && dd.Checked) dd.Checked = false; Shell.PrefDll = rd.Checked; };
                dd.CheckedChanged += (s, e) =>
                {
                    if (dd.Checked == Shell.PrefDragDefault) return;
                    if (dd.Checked && !Dialogs.Confirm(this, I18n.T("탐색기에서 파일을 끌어 다른 폴더에 놓으면 탐색기 대신 SwiftHaul 이 복사 · 이동합니다 (Shift = 이동, Ctrl = 복사 규칙은 같음). 특수 폴더(압축 파일 안 · 휴대폰 · 클라우드)와 바로 가기 만들기는 탐색기가 그대로 처리합니다. 끄면 즉시 원래대로 돌아갑니다."), "켜기", "취소", true)) { dd.Checked = false; return; }
                    Shell.PrefDragDefault = dd.Checked;
                    if (dd.Checked && !rd.Checked) rd.Checked = true;
                };
            }
            KitForm.Full(c, m); KitForm.Full(c, st); KitForm.Full(c, rd); KitForm.Full(c, dd);
            if (Win11Menu.Supported)
            {
                var w11 = new TCheck("Windows 11 첫 오른쪽 클릭 메뉴에도 SwiftHaul ('더 많은 옵션 표시' 없이)") { Checked = !_shot && Win11Menu.Pref && Win11Menu.Trusted };
                if (!_shot) w11.CheckedChanged += (s, e) =>
                {
                    if (w11.Checked == (Win11Menu.Pref && Win11Menu.Trusted)) return;
                    if (w11.Checked && !Win11Menu.Trusted && !Dialogs.Confirm(this, I18n.T("Windows 11 첫 메뉴에 넣으려면 SwiftHaul 메뉴 패키지의 서명 인증서(공개 키)를 이 PC 가 믿도록 한 번 등록해야 합니다. 관리자 권한(UAC)을 한 번 묻습니다. 끄면 패키지를 지웁니다."), "계속", "취소")) { w11.Checked = false; return; }
                    var err = Win11Menu.Apply(w11.Checked, true);
                    Kit.Set("shell.win11", w11.Checked);
                    if (err != null) { Dialogs.Error(this, err); w11.Checked = false; }
                };
                KitForm.Full(c, w11);
            }
            KitForm.Full(c, KitForm.Sub(Kit.Portable ? "포터블 판은 기본으로 꺼져 있습니다 (켜면 이 폴더의 SwiftHaul 을 등록)." : "설치 판은 메뉴 · 보내기 · 끌기 메뉴가 기본으로 켜져 있습니다. Windows 11 에서는 오른쪽 클릭 → '더 많은 옵션 표시' 안에 나타납니다."));
            f.Controls.Add(c);

            var up = new TCard("업데이트", "GitHub 릴리스에서 새 버전을 확인합니다");
            var auto = new TCheck("자동으로 확인 (하루 한 번)") { Checked = Updater.AutoCheck };
            var inst = new TCheck("받아 둔 새 버전을 창을 닫을 때 자동 설치") { Checked = Updater.AutoInstall };
            auto.CheckedChanged += (s, e) => Kit.Set("update.auto", auto.Checked);
            inst.CheckedChanged += (s, e) => Kit.Set("update.install", inst.Checked);
            KitForm.Full(up, auto); KitForm.Full(up, inst);
            KitForm.Full(up, KitForm.Sub("단축키로 찾기와 자동 실행을 켜지 않으면, SwiftHaul 은 쓸 때만 켜집니다."));
            f.Controls.Add(up);
        }

        // ── ⑤ 복사 방식 ──
        void BuildCopy(FlowLayoutPanel f)
        {
            var c = new TCard("기본값");
            var cf = new TCombo(420, Prefs.ConflictNames.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = (int)Prefs.Conflict };
            var vf = new TCheck("다 쓴 뒤 검증 (디스크에서 다시 읽어 해시 비교 — 시간이 더 걸림)") { Checked = Prefs.Verify };
            var q = new TCheck("같은 디스크를 쓰는 작업은 차례로 (다른 디스크끼리는 동시에)") { Checked = Jobs.QueueSameDisk };
            var nt = new TCheck("다 끝나면 알림 (SwiftHaul 창이 앞에 없을 때)") { Checked = Prefs.Notify };
            if (!_shot)
            {
                cf.SelectedIndexChanged += (s, e) => Prefs.Conflict = (Conflict)cf.SelectedIndex;
                vf.CheckedChanged += (s, e) => Prefs.Verify = vf.Checked;
                q.CheckedChanged += (s, e) => Jobs.QueueSameDisk = q.Checked;
                nt.CheckedChanged += (s, e) => Prefs.Notify = nt.Checked;
            }
            KitForm.Row(c, "같은 이름이 있으면", cf); KitForm.Full(c, vf); KitForm.Full(c, q); KitForm.Full(c, nt);
            f.Controls.Add(c);
            var x = new TCard("더 있어요");
            KitForm.Full(x, KitForm.Sub("시간 · 속성 · 추가 데이터 흐름(ADS) 보존(기본 켬) · 권한(ACL) 복사 · 동시 처리 수 · 버퍼 크기는 설정에서 바꿀 수 있습니다. 기본은 디스크 종류(SSD · HDD · 네트워크)를 보고 자동으로 정합니다."));
            f.Controls.Add(x);
        }

        // ── ⑥ 실험실 ──
        void BuildLabs(FlowLayoutPanel f)
        {
            var lab = new TCard("실험실", "모두 기본 꺼짐 · 설정 맨 아래에서도 켜고 끌 수 있습니다");
            foreach (var lb in Labs.All)
            {
                var it = lb;
                var cb = new TCheck("🧪 " + I18n.T(it.Name)) { Checked = !_shot && Labs.On(it.Id) };
                if (!_shot) cb.CheckedChanged += (s, e) =>
                {
                    if (cb.Checked == Labs.On(it.Id)) return;
                    if (cb.Checked && it.Risky && !Dialogs.Confirm(this, I18n.T(it.Desc) + "\n\n" + I18n.T(Labs.Warning), "켜기", "취소", true, "🧪 " + I18n.T(it.Name))) { cb.Checked = false; return; }
                    Labs.Set(it.Id, cb.Checked);
                };
                KitForm.Full(lab, L.Stack(cb, L.Text(I18n.T(it.Desc), true, 680)));
            }
            f.Controls.Add(lab);
        }

        // ── ⑦ 준비 완료 ──
        void BuildDone(FlowLayoutPanel f)
        {
            var c = new TCard("고른 내용");
            string On(bool b) => I18n.T(b ? "켜짐" : "꺼짐");
            var langs = new Dictionary<string, string> { ["auto"] = I18n.T("자동 (Windows 언어)"), ["ko"] = "한국어", ["en"] = "English" };
            var rows = new List<(string, string)>
            {
                ("테마", I18n.T(Kit.ThemeLabel(Kit.Get("theme", "auto")))),
                ("언어", langs.TryGetValue(Kit.Get("lang", "auto"), out var ln) ? ln : langs["auto"]),
                ("켤 때", MainForm.StartText()), ("찾기 단축키", Hotkey.Key.Length > 0 ? Hotkey.Key : I18n.T("꺼짐")),
                ("탐색기 메뉴", On(Shell.MenuOn) + " · " + I18n.T("보내기") + " " + On(Shell.SendToOn) + " · " + I18n.T("끌기 메뉴") + " " + On(Shell.DllOn) + " · " + I18n.T("끌어서 놓기 대체") + " " + On(Shell.DragDefaultOn)),
                ("자동 업데이트", On(Updater.AutoCheck)),
                ("같은 이름이 있으면", I18n.T(Prefs.ConflictNames[(int)Prefs.Conflict])),
                ("검증", On(Prefs.Verify)),
                ("실험실", _shot ? I18n.F("{0}개 켜짐", 0) : I18n.F("{0}개 켜짐", Labs.All.Count(x => Labs.On(x.Id)))),
            };
            foreach (var (k, v) in rows) KitForm.Row(c, k, L.Text(v, false, 520));
            f.Controls.Add(c);
            var h = new TCard("이렇게 쓰세요");
            KitForm.Full(h, KitForm.Sub("• 탐색기에서 오른쪽 클릭 → SwiftHaul → 복사할 곳 · 이동할 곳을 고르세요.\n• 탐색기에서 복사(Ctrl+C) · 잘라내기(Ctrl+X) 한 뒤 대상 폴더 빈 곳을 오른쪽 클릭 → 'SwiftHaul 로 붙여넣기'.\n• 파일을 SwiftHaul 창에 끌어다 놓아도 됩니다.\n• 명령 줄: swifthaul copy D:\\사진 E:\\백업 --verify\n\n이 마법사는 설정 › 처음 설정 다시 에서 언제든 다시 열 수 있습니다."));
            f.Controls.Add(h);
        }

        // ═══════════ 여는 곳 ═══════════
        /// <summary>마법사 열기 (열자마자 '본 것'). 끝나면: 테마 · 언어가 바뀌었으면 창을 다시 만들고, 아니면 after</summary>
        public static void Open(IWin32Window owner, Action after)
        {
            Kit.Set("setup.done", true);
            string th0 = Kit.Get("theme", "auto"), lg0 = Kit.Get("lang", "auto");
            int step = 0; Point? at = null;
            while (true)
            {
                using (var w = new SetupWizard(step))
                {
                    if (at != null) { w.StartPosition = FormStartPosition.Manual; w.Location = at.Value; }
                    w.ShowDialog(owner);
                    if (w.RestartAt < 0) break;
                    step = w.RestartAt; at = w.Location;
                }
            }
            if (Kit.Get("theme", "auto") != th0 || Kit.Get("lang", "auto") != lg0) Kit.RequestRebuild();
            else after?.Invoke();
        }

        /// <summary>(개발 · 검수용) 모든 단계를 화면 밖에 그려 PNG 로:  MapNow.exe --shot-setup &lt;폴더&gt; [--en]. 설정은 바꾸지 않음</summary>
        public static void Shot(string[] args)
        {
            string dir = args[1];
            Directory.CreateDirectory(dir);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            DevShot.On = true;
            I18n.Init(args.Contains("--en") ? "en" : "ko");
            foreach (var dark in new[] { false, true })
            {
                // 테마는 설정에 쓰지 않고 직접 고름 (ApplyTheme 과 같은 포인트 색)
                var t = (dark ? Theme.All[1] : Theme.All[0]).Clone();
                var bc = Kit.Meta.Brand;
                t.Accent = t.Dark ? Kit.Mix(bc, Color.White, 0.08) : Kit.Mix(bc, Color.Black, 0.06);
                t.AccentHover = Kit.Mix(t.Accent, Color.White, 0.12);
                t.AccentText = Kit.Luma(t.Accent) > 0.62 ? Color.Black : Color.White;
                T.Cur = t;
                for (int i = 0; i < Steps.Length; i++)
                {
                    using (var w = new SetupWizard(i, true))
                    {
                        w.StartPosition = FormStartPosition.Manual; w.Location = new Point(-30000, -30000);
                        w.Show(); Pump(500);
                        using (var bmp = new Bitmap(w.Width, w.Height))
                        {
                            w.DrawToBitmap(bmp, new Rectangle(Point.Empty, w.Size));
                            bmp.Save(Path.Combine(dir, "setup-" + (i + 1) + "-" + (dark ? "dark" : "light") + (I18n.En ? "-en" : "") + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                        w.Close();
                    }
                }
            }
        }
        static void Pump(int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); System.Threading.Thread.Sleep(15); } }
    }
}

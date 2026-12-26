// 화면 부품: 속도 그래프 · 끌어다 놓는 곳 · 폴더 고르기(새 Windows 대화 상자) · 같은 이름 대화 상자 · '어디로?' 대화 상자
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    /// <summary>속도 그래프 (0.5초마다 한 점, 최근 2분)</summary>
    sealed class SpeedGraph : Control
    {
        public Job Job;
        public SpeedGraph(int w, int h)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = new Size(w, h);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; Theme.HQ(g);
            using (var bg = new SolidBrush(TCard.CardFill)) g.FillRectangle(bg, ClientRectangle);
            var r = new RectangleF(1, T.Dpi(4), Width - 2, Height - T.Dpi(6));
            using (var p = Theme.RoundRect(r, T.Dpi(8)))
            {
                using (var b = new SolidBrush(Kit.Mix(TCard.CardFill, t.Window, 0.5))) g.FillPath(b, p);
                using (var pen = new Pen(t.Border)) g.DrawPath(pen, p);
            }
            double[] v;
            lock (Job?.Speeds ?? new List<double>()) v = Job?.Speeds.Skip(Math.Max(0, (Job?.Speeds.Count ?? 0) - 240)).ToArray() ?? new double[0];
            if (v.Length < 2)
            {
                TextRenderer.DrawText(g, I18n.T("속도 그래프 — 작업이 시작되면 그려집니다"), t.Small, Rectangle.Round(r), t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            double max = Math.Max(1, v.Max()) * 1.15;
            float x0 = r.Left + T.Dpi(6), x1 = r.Right - T.Dpi(6), y0 = r.Bottom - T.Dpi(6), y1 = r.Top + T.Dpi(18);
            // 가로 눈금 (최대의 1/2)
            using (var pen = new Pen(Color.FromArgb(60, t.SubText)) { DashStyle = DashStyle.Dot })
                g.DrawLine(pen, x0, (y0 + y1) / 2, x1, (y0 + y1) / 2);
            int n = 240;
            var pts = new List<PointF>();
            for (int i = 0; i < v.Length; i++)
            {
                float x = x1 - (v.Length - 1 - i) * (x1 - x0) / (n - 1);
                float y = (float)(y0 - (y0 - y1) * (v[i] / max));
                pts.Add(new PointF(Math.Max(x0, x), y));
            }
            var area = new List<PointF>(pts) { new PointF(pts.Last().X, y0), new PointF(pts[0].X, y0) };
            using (var b = new LinearGradientBrush(new RectangleF(x0, y1 - 1, x1 - x0, y0 - y1 + 2), Color.FromArgb(t.Dark ? 110 : 80, t.Accent), Color.FromArgb(10, t.Accent), LinearGradientMode.Vertical))
                g.FillPolygon(b, area.ToArray());
            using (var pen = new Pen(t.Accent, T.Dpi(2)) { LineJoin = LineJoin.Round }) g.DrawLines(pen, pts.ToArray());
            TextRenderer.DrawText(g, I18n.F("최고 {0}/s · 지금 {1}/s", Kit.Size(v.Max()), Kit.Size(Program.Speed(Job))), t.Small, new Point((int)x0 + T.Dpi(2), (int)r.Top + T.Dpi(3)), t.SubText);
        }
    }

    /// <summary>끌어다 놓는 곳</summary>
    sealed class DropZone : Control
    {
        bool _over;
        public string Title = "", Hint = "";
        public event Action<string[]> Dropped;
        public DropZone(int w, int h)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Size = new Size(w, h); AllowDrop = true; Cursor = Cursors.Hand;
        }
        protected override void OnDragEnter(DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effect = DragDropEffects.Copy; _over = true; Invalidate(); } base.OnDragEnter(e); }
        protected override void OnDragLeave(EventArgs e) { _over = false; Invalidate(); base.OnDragLeave(e); }
        protected override void OnDragDrop(DragEventArgs e) { _over = false; Invalidate(); if (e.Data.GetData(DataFormats.FileDrop) is string[] f && f.Length > 0) BeginInvoke(new Action(() => Dropped?.Invoke(f))); base.OnDragDrop(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; Theme.HQ(g);
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            using (var p = Theme.RoundRect(r, T.Dpi(14)))
            {
                using (var b = new SolidBrush(_over ? Color.FromArgb(t.Dark ? 50 : 30, t.Accent) : t.Surface)) g.FillPath(b, p);
                using (var pen = new Pen(_over ? t.Accent : t.Border, T.Dpi(2)) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, p);
            }
            // 문서 두 장 + 오른쪽 화살표
            int cx = Width / 2, top = Height / 2 - T.Dpi(60), s = T.Dpi(34);
            using (var pen = new Pen(_over ? t.Accent : t.SubText, T.Dpi(24) / 10f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawRectangle(pen, cx - s - T.Dpi(10), top, s * 3 / 4, s);
                g.DrawLine(pen, cx - T.Dpi(6), top + s / 2, cx + s - T.Dpi(4), top + s / 2);
                g.DrawLine(pen, cx + s - T.Dpi(14), top + s / 2 - T.Dpi(9), cx + s - T.Dpi(4), top + s / 2);
                g.DrawLine(pen, cx + s - T.Dpi(14), top + s / 2 + T.Dpi(9), cx + s - T.Dpi(4), top + s / 2);
            }
            var tr = new Rectangle(0, top + s + T.Dpi(16), Width, T.Dpi(30));
            TextRenderer.DrawText(g, I18n.T(Title), t.Header, tr, t.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, I18n.T(Hint), t.Font, new Rectangle(T.Dpi(20), tr.Bottom + T.Dpi(4), Width - T.Dpi(40), T.Dpi(60)), t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
        }
    }

    /// <summary>Windows 의 새 폴더 고르기 대화 상자 (IFileOpenDialog + FOS_PICKFOLDERS)</summary>
    static class FolderPicker
    {
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogRCW { }
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint c, IntPtr f); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i);
            void Advise(IntPtr e, out uint c); void Unadvise(uint c);
            void SetOptions(uint o); void GetOptions(out uint o);
            void SetDefaultFolder(IShellItem i); void SetFolder(IShellItem i); void GetFolder(out IShellItem i); void GetCurrentSelection(out IShellItem i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string n); void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string n);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t); void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string t); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
            void GetResult(out IShellItem i);
        }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem { void BindToHandler(IntPtr a, ref Guid b, ref Guid c, out IntPtr d); void GetParent(out IShellItem p); void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name); void GetAttributes(uint m, out uint a); void Compare(IShellItem o, uint h, out int r); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr bc, ref Guid riid, out IShellItem item);

        public static string Pick(IWin32Window owner, string title, string start)
        {
            try
            {
                var d = (IFileDialog)new FileOpenDialogRCW();
                d.SetOptions(0x20 | 0x40 | 0x800 | 0x1000);   // PICKFOLDERS · FORCEFILESYSTEM · PATHMUSTEXIST · FILEMUSTEXIST
                d.SetTitle(I18n.T(title));
                d.SetOkButtonLabel(I18n.T("이 폴더로"));
                if (!string.IsNullOrEmpty(start) && Directory.Exists(start))
                {
                    var g = typeof(IShellItem).GUID;
                    SHCreateItemFromParsingName(start, IntPtr.Zero, ref g, out var si);
                    d.SetFolder(si);
                }
                if (d.Show(owner?.Handle ?? IntPtr.Zero) != 0) return null;
                d.GetResult(out var r);
                r.GetDisplayName(0x80058000, out string path);   // SIGDN_FILESYSPATH
                return path;
            }
            catch (Exception ex)
            {
                Kit.Log("새 폴더 대화 상자 실패, 옛 것으로: " + ex.Message);
                using (var f = new FolderBrowserDialog { Description = I18n.T(title), SelectedPath = start ?? "" })
                    return f.ShowDialog(owner) == DialogResult.OK ? f.SelectedPath : null;
            }
        }
    }

    static class Prefs
    {
        public static readonly string[] ConflictKeys = { "ask", "overwrite", "skip", "newer", "rename", "changed" };
        public static readonly string[] ConflictNames = { "물어보기", "덮어쓰기", "건너뛰기", "새것만 (원본이 더 새로우면 덮어쓰기)", "이름 바꾸기 (둘 다 남김)", "바뀐 것만 (크기 · 시간이 같으면 건너뛰기)" };
        public static Conflict Conflict { get => (Conflict)Math.Max(0, Array.IndexOf(ConflictKeys, Kit.Get("conflict", "ask"))); set => Kit.Set("conflict", value == MapNow.Conflict.Ask ? null : ConflictKeys[(int)value]); }
        public static bool Verify { get => Kit.GetBool("verify", false); set => Kit.Set("verify", value ? (object)true : null); }
        public static string Hash { get => Kit.Get("hash", "xxhash"); set => Kit.Set("hash", value == "xxhash" ? null : value); }
        public static bool Acl { get => Kit.GetBool("keep.acl", false); set => Kit.Set("keep.acl", value ? (object)true : null); }
        public static bool Times { get => Kit.GetBool("keep.times", true); set => Kit.Set("keep.times", value ? null : (object)false); }
        public static bool Attrs { get => Kit.GetBool("keep.attrs", true); set => Kit.Set("keep.attrs", value ? null : (object)false); }
        public static bool Streams { get => Kit.GetBool("keep.streams", true); set => Kit.Set("keep.streams", value ? null : (object)false); }
        public static int Threads { get => (int)Kit.GetNum("threads", 0); set => Kit.Set("threads", value == 0 ? null : (object)value); }
        public static int BufMB { get => (int)Kit.GetNum("bufmb", 0); set => Kit.Set("bufmb", value == 0 ? null : (object)value); }
        /// <summary>auto | on | off</summary>
        public static string NoBuf { get => Kit.Get("nobuf", "auto"); set => Kit.Set("nobuf", value == "auto" ? null : value); }
        public static bool Notify { get => Kit.GetBool("notify", true); set => Kit.Set("notify", value ? null : (object)false); }
        public static bool Sound { get => Kit.GetBool("sound", false); set => Kit.Set("sound", value ? (object)true : null); }
        public static bool Eject { get => Kit.GetBool("eject", false); set => Kit.Set("eject", value ? (object)true : null); }
        public static List<string> Recent
        {
            get => (Kit.Get("recent.dest", "") ?? "").Split('|').Where(x => x.Length > 0).ToList();
        }
        public static void AddRecent(string d)
        {
            var l = Recent; l.RemoveAll(x => string.Equals(x, d, StringComparison.OrdinalIgnoreCase)); l.Insert(0, d);
            Kit.Set("recent.dest", string.Join("|", l.Take(8)));
        }

        /// <summary>설정 · 실험실 값을 담은 새 작업 설명</summary>
        public static JobSpec Spec(OpKind op, IEnumerable<string> src, string dest)
        {
            var s = new JobSpec
            {
                Op = op, Sources = src.ToList(), Dest = dest, Conflict = Conflict, Verify = Verify, HashKind = Hash,
                Acl = Acl, Times = Times, Attrs = Attrs, Streams = Streams, Threads = Threads, BufMB = BufMB,
                NoBuffer = NoBuf == "on" ? true : NoBuf == "off" ? false : (bool?)null,
                LimitMBps = Labs.On("limit") ? Labs.LimitMBps : 0, Quiet = Labs.On("quiet"),
            };
            return s;
        }
    }

    /// <summary>ADB 기기 안 폴더 · 파일 고르기 (folder=false: 대상 폴더 하나, items=true: 원본 여러 개)</summary>
    static class AdbBrowser
    {
        public static List<string> Pick(IWin32Window owner, string serial, string model, string start, bool items)
        {
            string cur = start; List<string> result = null;
            while (true)
            {
                List<(string name, bool dir)> list;
                try { list = Adb.Items(serial, cur); } catch (Exception ex) { Dialogs.Error(owner, ex.Message); return null; }
                if (!items) list = list.Where(x => x.dir).ToList();
                TList l = null; string go = null;
                var btns = items ? new[] { "고른 것 가져오기", "이 폴더 통째로", "취소" } : new[] { "이 폴더로", "새 폴더…", "취소" };
                int r = Dialogs.Custom(owner, model + " (ADB)", "adb:" + cur, btns, b =>
                {
                    l = new TList { Width = T.Dpi(620), Height = T.Dpi(340), Sortable = false };
                    l.Col("이름", 600);
                    var rows = new List<TRow>();
                    if (cur.Count(c => c == '/') > 2) rows.Add(new TRow("..", "📁 .."));
                    rows.AddRange(list.Select(x => new TRow(x.name + (x.dir ? "/" : ""), (x.dir ? "📁 " : "📄 ") + x.name)));
                    l.SetRows(rows);
                    l.RowActivated += row => { var t = (string)row.Tag; if (t == ".." || t.EndsWith("/")) { go = t; b.Close(); } };
                    b.Body.Controls.Add(l);
                    b.Body.Controls.Add(L.Text(I18n.T(items ? "두 번 눌러 폴더로 들어가기 · Ctrl / Shift 로 여러 개" : "두 번 눌러 폴더로 들어가기"), true));
                }, 680);
                if (go != null)
                {
                    cur = go == ".." ? cur.Substring(0, cur.TrimEnd('/').LastIndexOf('/')) : cur.TrimEnd('/') + "/" + go.TrimEnd('/');
                    if (cur.Length == 0) cur = "/";
                    continue;
                }
                string Spec(string pth) => "adb:" + serial + ":" + pth;
                if (r == 0)
                {
                    if (!items) return new List<string> { Spec(cur) };
                    var sel = l.SelectedRows.Select(x => (string)x.Tag).Where(t => t != "..").ToList();
                    if (sel.Count == 0) { Dialogs.Info(owner, I18n.T("가져올 항목을 고르세요.")); continue; }
                    return sel.Select(t => Spec(cur.TrimEnd('/') + "/" + t.TrimEnd('/'))).ToList();
                }
                if (r == 1)
                {
                    if (items) return new List<string> { Spec(cur) };
                    var name = Dialogs.Input(owner, I18n.T("새 폴더 이름"), "", model);
                    if (!string.IsNullOrWhiteSpace(name)) { Adb.Sh(serial, "mkdir -p '" + (cur.TrimEnd('/') + "/" + name.Trim()).Replace("'", "'\\''") + "'", out _); cur = cur.TrimEnd('/') + "/" + name.Trim(); }
                    continue;
                }
                return result;
            }
        }
    }

    static class Dlg
    {
        /// <summary>같은 이름이 있을 때 묻기 (원본 · 대상 크기 · 날짜를 보여 줌)</summary>
        public static (ConflictChoice, bool) Conflict(IWin32Window owner, ConflictInfo ci)
        {
            var it = ci.Item;
            TCheck all = null;
            string Line(string who, long size, DateTime t) => I18n.F("{0}: {1} · {2}", I18n.T(who), Kit.Size(size), t.ToString("yyyy-MM-dd HH:mm:ss"));
            string newer = it.Written > ci.DstTime.ToFileTime() + 20_000_000 ? I18n.T("원본이 더 새롭습니다") : ci.DstTime.ToFileTime() > it.Written + 20_000_000 ? I18n.T("대상이 더 새롭습니다") : I18n.T("수정한 시간이 같습니다");
            int r = Dialogs.Custom(owner, I18n.T("같은 이름이 있습니다"),
                I18n.F("{0}\n\n{1}\n{2}\n{3}", ci.Dst, Line("원본", it.Size, ci.SrcTime), Line("대상", ci.DstSize, ci.DstTime), newer),
                new[] { "덮어쓰기", "건너뛰기", "새것만", "이름 바꾸기", "작업 취소" },
                b => { all = new TCheck("남은 것 모두에 같은 선택 적용") { Margin = new Padding(0, T.Dpi(6), 0, 0) }; b.Body.Controls.Add(all); }, 640);
            bool a = all?.Checked ?? false;
            switch (r)
            {
                case 0: return (ConflictChoice.Overwrite, a);
                case 1: return (ConflictChoice.Skip, a);
                case 2: return (ConflictChoice.Newer, a);
                case 3: return (ConflictChoice.Rename, a);
                case 4: return (ConflictChoice.Cancel, false);
                default: return (ConflictChoice.Skip, false);   // 닫음 = 이번 것만 건너뛰기
            }
        }

        /// <summary>'어디로?' — 최근 대상 · 찾아보기 · 복사/이동 · 같은 이름 처리 · 검증. null = 취소</summary>
        public static JobSpec Where(IWin32Window owner, List<string> src, OpKind? op)
        {
            string dest = null;
            var recent = Prefs.Recent.Where(x => Device.Is(x) || Directory.Exists(x)).ToList();
            TSegment seg = null; TCombo cf = null; TCheck vf = null, ej = null; TInput box = null;
            string what = src.Count == 1 ? Device.Leaf(src[0]) : I18n.F("{0}개 항목", src.Count);
            int r = Dialogs.Custom(owner, op == OpKind.Move ? I18n.T("어디로 이동할까요?") : op == OpKind.Copy ? I18n.T("어디로 복사할까요?") : I18n.T("어디로 보낼까요?"),
                I18n.F("{0} — {1}", what, Device.Is(src[0]) ? src[0] : Path.GetDirectoryName(src[0].TrimEnd('\\')) ?? src[0]),
                new[] { "시작", "취소" },
                b =>
                {
                    var t = T.Cur;
                    box = new TInput(420); box.Box.Text = recent.FirstOrDefault() ?? "";
                    var br = new TButton("찾아보기…", BtnKind.Normal, "");
                    br.Click += (s, e) => { var p = FolderPicker.Pick(b, "대상 폴더 고르기", box.Box.Text); if (p != null) box.Box.Text = p; };
                    b.Body.Controls.Add(L.Text(I18n.T("대상 폴더"), false));
                    b.Body.Controls.Add(L.Row(box, br));
                    b.Body.Controls.Add(Quick(b, p => box.Box.Text = p));
                    if (recent.Count > 0)
                    {
                        var rr = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(T.Dpi(560), 0), BackColor = t.Window, Margin = new Padding(0, T.Dpi(4), 0, T.Dpi(6)) };
                        foreach (var d in recent.Take(6))
                        {
                            string dd = d;
                            var rb = new TButton(ShortName(d), BtnKind.Ghost, "") { Margin = new Padding(0, 0, T.Dpi(4), T.Dpi(4)) };
                            rb.Click += (s, e) => box.Box.Text = dd;
                            rr.Controls.Add(rb);
                        }
                        b.Body.Controls.Add(L.Text(I18n.T("최근"), true));
                        b.Body.Controls.Add(rr);
                    }
                    seg = new TSegment(I18n.T("복사"), I18n.T("이동")) { SelectedIndex = op == OpKind.Move ? 1 : 0, Margin = new Padding(0, T.Dpi(6), 0, T.Dpi(6)) };
                    b.Body.Controls.Add(seg);
                    cf = new TCombo(420, Prefs.ConflictNames.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = (int)Prefs.Conflict };
                    b.Body.Controls.Add(L.Text(I18n.T("같은 이름이 있으면"), true));
                    b.Body.Controls.Add(cf);
                    vf = new TCheck("다 쓴 뒤 검증 (디스크에서 다시 읽어 해시 비교)") { Checked = Prefs.Verify, Margin = new Padding(0, T.Dpi(8), 0, 0) };
                    b.Body.Controls.Add(vf);
                    ej = new TCheck("다 끝나면 USB · SD 카드 안전하게 꺼내기 (대상이 이동식일 때)") { Checked = Prefs.Eject };
                    b.Body.Controls.Add(ej);
                    b.CanClose = i =>
                    {
                        if (i != 0) return true;
                        dest = CheckDest(b, box.Box.Text); return dest != null;
                    };
                }, 620);
            if (r != 0 || dest == null) return null;
            var spec = Prefs.Spec(seg.SelectedIndex == 1 ? OpKind.Move : OpKind.Copy, src, dest);
            spec.Conflict = (MapNow.Conflict)Math.Max(0, cf.SelectedIndex);
            spec.Verify = vf.Checked;
            spec.Eject = ej.Checked && IsRemovable(dest);
            Prefs.Eject = ej.Checked;
            Prefs.AddRecent(dest);
            return spec;
        }

        /// <summary>대상 확인: 경로 · mtp:… 를 받아 정리, 없으면 만들지 묻기. 문제 있으면 null</summary>
        public static string CheckDest(IWin32Window owner, string text)
        {
            string p = (text ?? "").Trim().Trim('"');
            if (p.Length == 0) { Dialogs.Error(owner, I18n.T("대상 폴더를 고르세요.")); return null; }
            if (Device.Is(p))
            {
                try { Device.Resolve(p); return p; }
                catch (Exception ex) { Dialogs.Error(owner, ex.Message); return null; }
            }
            try { p = Path.GetFullPath(p); } catch { Dialogs.Error(owner, I18n.T("폴더 경로가 올바르지 않습니다.")); return null; }
            if (!Directory.Exists(p) && !Dialogs.Confirm(owner, I18n.F("{0} 폴더가 없습니다. 만들까요?", p), "만들기")) return null;
            return p;
        }

        public static bool IsRemovable(string p)
        {
            try { return !Device.Is(p) && Native.Volume(Path.GetFullPath(p)).Kind == Native.Kind.Removable; } catch { return false; }
        }

        /// <summary>빠른 대상: 꽂혀 있는 USB · SD 카드 + 휴대폰 · 기기 폴더 고르기</summary>
        public static Control Quick(IWin32Window owner, Action<string> set)
        {
            var t = T.Cur;
            var row = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(T.Dpi(640), 0), BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(4), 0, T.Dpi(4)) };
            void Put(List<(string text, Action go)> l) { row.SuspendLayout(); foreach (var (text, go) in l) { var b = new TButton(text, BtnKind.Ghost, "") { Margin = new Padding(0, 0, T.Dpi(4), T.Dpi(4)) }; b.Click += (s, e) => go(); row.Controls.Add(b); row.Controls.SetChildIndex(b, row.Controls.Count - 2); } row.ResumeLayout(true); }
            // 드라이브 · 휴대폰은 물어보는 데 오래 걸릴 수 있어 화면을 먼저 보이고 뒤에서 찾아 넣음
            Late.Run(row, () => Device.Removable().Select(d => (Device.DriveLabel(d), d.Name)).ToList(), l => Put(l.Select(d => { var root = d.Item2; return ("💾 " + d.Item1, (Action)(() => { var p = FolderPicker.Pick(owner, "USB · SD 카드의 폴더 고르기", root); set(p ?? root); })); }).ToList()));
            Late.Run(row, () => Late.Phones(), l => Put(l.Select(d => { var x = d; return ("📱 " + x.model + " · " + x.store + " (ADB)", (Action)(() => { var r = AdbBrowser.Pick(owner, x.serial, x.model, x.path, false); if (r != null && r.Count == 1) set(r[0]); })); }).ToList()));
            var ph = new TButton("📱 " + I18n.T("휴대폰 · 기기…"), BtnKind.Ghost, "") { Margin = new Padding(0, 0, T.Dpi(4), T.Dpi(4)) };
            ph.Click += (s, e) =>
            {
                try { var p = Device.PickFolder(owner, "휴대폰 · 기기의 폴더 고르기 (내 PC › 휴대폰 › 내부 저장공간 …)", true); if (p != null) set(p); }
                catch (Exception ex) { Dialogs.Error(owner, ex.Message); }
            };
            row.Controls.Add(ph);
            return row;
        }

        public static string ShortName(string d)
        {
            string n = Path.GetFileName(d.TrimEnd('\\'));
            return string.IsNullOrEmpty(n) ? d : n + "  (" + (Path.GetPathRoot(d) ?? "").TrimEnd('\\') + ")";
        }
    }

    /// <summary>오래 걸릴 수 있는 물음(휴대폰 · 이동식 · 네트워크 폴더)을 뒤에서 하고, 칸이 아직 있으면 창 쪽에서 채움. 페이지를 만들 때 창이 멈추지 않게</summary>
    static class Late
    {
        public static void Run<TR>(Control c, Func<TR> ask, Action<TR> show)
        {
            var th = new System.Threading.Thread(() =>
            {
                TR r; try { r = ask(); } catch (Exception ex) { Kit.Log("뒤에서 묻기 실패: " + ex.GetType().Name + " " + ex.Message); return; }
                void Go() { if (!c.IsDisposed) try { show(r); } catch (Exception ex) { Kit.Log("뒤에서 채우기 실패: " + ex.Message); } }
                var f = Host.Cur ?? (Control)MainForm.Cur; try { if (f != null && f.IsHandleCreated) f.BeginInvoke(new Action(Go)); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "late" };
            th.SetApartmentState(System.Threading.ApartmentState.STA); th.Start();
        }
        /// <summary>ADB 로 연결된 휴대폰의 저장소들</summary>
        public static List<(string serial, string model, string store, string path)> Phones() { var l = new List<(string, string, string, string)>(); if (Adb.Pref && (App.Test.Length > 0 || Adb.Exe != null)) foreach (var d in Adb.Devices()) foreach (var (n, p) in Adb.Storages(d.Serial)) l.Add((d.Serial, d.Model, n, p)); return l; }
    }
}

// SwiftMV 의 '먼저 보기': 하기 전에 무엇이 얼마나 옮겨지고 어디서 이름이 겹치는지 보여 주고, 겹치는 것마다 할 일을 정함. 자주 쓰는 짝(원본 ↔ 대상)도 여기
//   · 계획은 약속이 아니라 '그때 본 것': 시작한 뒤 계획과 달라진 자리는 덮어쓰지 않고 둘 다 남김
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    public enum ClashKind { Same, Newer, Older, Different, Blocked }
    /// <summary>이름이 겹치는 파일 하나: 계획할 때 본 양쪽의 모습과 할 일</summary>
    public sealed class Clash { public string Src, Dst; public long SrcSize, DstSize, SrcTime, DstTime; public ClashKind Kind; public ConflictChoice Do; }

    public sealed class MovePlan
    {
        public JobSpec Spec; public long Files, Folders, Bytes, Free = -1; public int Online, Links; public bool Rename; public List<Clash> Clashes = new List<Clash>(); /// <summary>할 수 없거나 알아 둘 일</summary>
        public List<string> Stops = new List<string>(), Notes = new List<string>();
        public long Need => Rename ? 0 : Math.Max(0, Bytes - Clashes.Where(c => c.Do == ConflictChoice.Skip).Sum(c => c.SrcSize));
        public static ConflictChoice Default(ClashKind k) => k == ClashKind.Newer ? ConflictChoice.Overwrite : k == ClashKind.Different ? ConflictChoice.Rename : ConflictChoice.Skip;

        /// <summary>양쪽을 훑어만 봄 (아무것도 바꾸지 않음, 파일 안도 열지 않음)</summary>
        public static MovePlan Make(JobSpec s, Action<string, long> prog, CancellationToken ct)
        {
            var p = new MovePlan { Spec = s }; string dest = Path.GetFullPath(s.Dest); var ex = s.Exclude.Select(x => new Regex("^" + Regex.Escape(x).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase)).ToList(); bool Out(string n) => ex.Any(r => r.IsMatch(n)); var srcs = s.Sources.Select(x => Path.GetFullPath(x).TrimEnd('\\')).Select(x => x.Length == 2 ? x + "\\" : x).ToList(); string real = Native.Real(dest).TrimEnd('\\') + "\\"; bool fat = false; try { var v = Native.Volume(dest); fat = (v.FS ?? "").StartsWith("FAT", StringComparison.OrdinalIgnoreCase); p.Free = Native.FreeSpace(dest); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { }
            if (s.Op == OpKind.Move) { var all = new HashSet<string>(srcs, StringComparer.OrdinalIgnoreCase); srcs.RemoveAll(q => { for (var u = Path.GetDirectoryName(q); u != null; u = Path.GetDirectoryName(u)) if (all.Contains(u)) return true; return false; }); } p.Rename = s.Op == OpKind.Move && srcs.All(x => Native.SameVolume(x, dest));
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase); bool twin = srcs.Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase).Count() < srcs.Count; if (twin) p.Notes.Add(I18n.T("이름이 같은 원본이 여럿 있습니다. 하나만 그 이름을 쓰고 나머지는 '이름 (2)' 처럼 둘 다 남깁니다."));
            foreach (var x in srcs)
            {
                ct.ThrowIfCancellationRequested(); if (!Native.Stat(x, out var a)) { p.Stops.Add(I18n.F("찾을 수 없음: {0}", x)); continue; } string name = Path.GetFileName(x); if (name.Length == 0) name = x.Substring(0, 1) + "_drive"; string to = Path.Combine(dest, name);
                if (string.Equals(Native.Real(Path.GetDirectoryName(x) ?? x).TrimEnd('\\') + "\\", real, StringComparison.OrdinalIgnoreCase)) { if (s.Op == OpKind.Move) { p.Stops.Add(I18n.F("이미 그 폴더에 있음: {0}", x)); continue; } p.Notes.Add(I18n.F("같은 폴더라 새 이름으로 복사본을 만듦: {0}", name)); }
                else if ((a.Attr & Native.A_DIR) != 0 && real.StartsWith(Native.Real(x).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) { p.Stops.Add(I18n.F("폴더를 그 안으로 복사 · 이동할 수 없습니다: {0}", x)); continue; }
                if ((a.Attr & Native.A_DIR) == 0) { File_(x, to, ((long)a.SizeHigh << 32) | a.SizeLow, a.Written, a.Attr); continue; } if (s.Op == OpKind.Move && Native.IsLink(x)) { if (!p.Rename) p.Stops.Add(I18n.F("다른 폴더를 가리키는 연결이라 옮기지 않음: {0}", x)); continue; } Walk(x, to);
            }
            if (p.Free >= 0 && p.Need > p.Free) p.Stops.Add(I18n.F("대상 디스크의 공간이 모자랍니다: 필요 {0} · 남음 {1}", Kit.Size(p.Need), Kit.Size(p.Free))); if (p.Online > 0 && !p.Rename) p.Notes.Add(I18n.F("온라인에만 있는 파일 {0}개를 내려받게 됩니다.", p.Online.ToString("N0"))); if (p.Links > 0) p.Notes.Add(I18n.F("연결 폴더(정션) {0}개는 따라가지 않습니다.", p.Links)); return p;

            void Walk(string sd, string dd)
            {
                ct.ThrowIfCancellationRequested(); p.Folders++; prog?.Invoke(sd, p.Files); List<Native.WIN32_FIND_DATA> l; try { l = Native.List(sd).ToList(); } catch (IOException e) { p.Stops.Add(e.Message); return; } bool there = Native.Stat(dd, out var da); if (there && (da.Attr & Native.A_DIR) == 0) { p.Stops.Add(I18n.F("같은 이름의 파일이 있어 폴더를 만들 수 없음: {0}", dd)); return; }
                foreach (var d in l) { if (Out(d.Name)) continue; string a = sd.TrimEnd('\\') + "\\" + d.Name, b = dd + "\\" + d.Name; if ((d.Attr & Native.A_DIR) != 0) { if (Native.IsLink(d)) { p.Links++; continue; } Walk(a, b); } else File_(a, b, ((long)d.SizeHigh << 32) | d.SizeLow, d.Written, d.Attr, there); }
            }
            void File_(string a, string b, long n, long w, uint attr, bool look = true)
            {
                p.Files++; p.Bytes += n; if (Cloud.Online(attr)) p.Online++; if (fat && n > 0xFFFFFFFFL && !p.Rename) p.Stops.Add(I18n.F("FAT32 에는 4 GB 넘는 파일을 담을 수 없음: {0}", a)); if (twin && !used.Add(b)) return; if (!look || string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || !Native.Stat(b, out var e)) return;
                var c = new Clash { Src = a, Dst = b, SrcSize = n, SrcTime = w, DstSize = ((long)e.SizeHigh << 32) | e.SizeLow, DstTime = e.Written }; long dt = w - c.DstTime; c.Kind = (e.Attr & Native.A_DIR) != 0 ? ClashKind.Blocked : Math.Abs(dt) <= 20_000_000 ? c.DstSize == n ? ClashKind.Same : ClashKind.Different : dt > 0 ? ClashKind.Newer : ClashKind.Older; if (c.Kind == ClashKind.Blocked) p.Stops.Add(I18n.F("같은 이름의 폴더가 있어 파일을 놓을 수 없음: {0}", b)); c.Do = Default(c.Kind); p.Clashes.Add(c);
            }
        }
        /// <summary>계획대로 할 작업</summary>
        public JobSpec Ready() { var s = Spec.Clone(); s.Plan = new Dictionary<string, Clash>(StringComparer.OrdinalIgnoreCase); foreach (var c in Clashes) s.Plan[c.Dst] = c; return s; }
    }

    /// <summary>자주 쓰는 짝: 어디에서 어디로 · 어떻게</summary>
    public sealed class Pair
    {
        public string Name = "", Src = "", Dest = "", Exclude = ""; public bool Move, Inside = true, Verify;
        static readonly object _l = new object();
        public static List<Pair> All { get { lock (_l) { try { return (MiniJson.Arr(MiniJson.Parse(Kit.Get("mv.pairs", "[]"))) ?? new List<object>()).Select(o => new Pair { Name = MiniJson.Str(o, "name") ?? "", Src = MiniJson.Str(o, "src") ?? "", Dest = MiniJson.Str(o, "dest") ?? "", Exclude = MiniJson.Str(o, "ex") ?? "", Move = MiniJson.Bool(o, false, "move"), Inside = MiniJson.Bool(o, true, "inside"), Verify = MiniJson.Bool(o, false, "verify") }).Where(p => p.Src.Length > 0 && p.Dest.Length > 0).ToList(); } catch (Exception) { return new List<Pair>(); } } } set { lock (_l) Kit.Set("mv.pairs", MiniJson.Write(value.Select(p => (object)MiniJson.O("name", p.Name, "src", p.Src, "dest", p.Dest, "ex", p.Exclude, "move", p.Move, "inside", p.Inside, "verify", p.Verify)).ToList())); } }
        public JobSpec Spec()
        {
            if (!Native.IsDir(Src)) throw new IOException(I18n.F("원본 폴더가 지금 없습니다: {0}", Src)); var root = Path.GetPathRoot(Dest); if (!Native.IsDir(root)) throw new IOException(I18n.F("대상 드라이브가 지금 없습니다: {0}", root)); var src = Inside ? Native.List(Src).Where(d => (d.Attr & Native.A_SYSTEM) == 0).Select(d => Src.TrimEnd('\\') + "\\" + d.Name).ToList() : new List<string> { Src }; if (src.Count == 0) throw new IOException(I18n.F("옮길 것이 없습니다: {0}", Src));
            var s = Prefs.Spec(Move ? OpKind.Move : OpKind.Copy, src, Dest); s.Verify = Verify; s.Exclude = Exclude.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).ToList(); s.Title = I18n.T(Move ? "이동" : "복사") + " · " + Name; return s;
        }
    }

    sealed class PlanForm : ToolForm
    {
        readonly JobSpec _s; MovePlan _p; readonly TList _l; readonly TButton _go; readonly Label _sum; readonly TCombo[] _all = new TCombo[4]; bool _own; public bool Started; readonly Action<JobSpec> _start;
        static readonly ConflictChoice[] Ways = { ConflictChoice.Skip, ConflictChoice.Overwrite, ConflictChoice.Rename }; static readonly string[] WayNames = { "그대로 둠", "덮어쓰기", "둘 다 남김" }; static readonly string[] Kinds = { "똑같음", "원본이 새것", "대상이 새것", "시각은 같고 크기가 다름", "막힘" };
        public PlanForm(JobSpec s, Action<JobSpec> start) : base(null, "먼저 보기", 1100, 700)
        {
            _s = s; _start = start; _sum = L.Text("", false, 1040); Row(_sum); var row = new List<Control> { Lb("같은 이름이 있으면") }; for (int i = 0; i < 4; i++) { int k = i; row.Add(Lb(Kinds[i])); var c = _all[i] = new TCombo(118, WayNames.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = Array.IndexOf(Ways, MovePlan.Default((ClashKind)i)) }; c.SelectedIndexChanged += (a, b) => { if (_own || _p == null) return; foreach (var x in _p.Clashes.Where(x => (int)x.Kind == k)) x.Do = Ways[c.SelectedIndex]; Fill(); }; row.Add(c); } Row(row.ToArray());
            _l = new TList { Dock = DockStyle.Fill, Sortable = false }; _l.Col("이름", 330).Col("원본", 190).Col("대상", 190).Col("무엇이 다른가", 170).Col("할 일", 110); _l.RowActivated += r => { if (!(r.Tag is Clash c) || c.Kind == ClashKind.Blocked) return; c.Do = Ways[(Array.IndexOf(Ways, c.Do) + 1) % 3]; r.Cells[4] = I18n.T(WayNames[Array.IndexOf(Ways, c.Do)]); _l.RefreshRows(); Sum_(); }; Mid.Controls.Add(_l); Btn("닫기", BtnKind.Normal, Close); _go = Btn(s.Op == OpKind.Move ? "이대로 이동" : "이대로 복사", BtnKind.Primary, Go); _go.Enabled = false; Btn("다시 보기", BtnKind.Normal, Look); Shown += (a, b) => Look();
        }
        void Look() { if (Cts != null) return; _go.Enabled = false; string at = ""; long n = 0; var tm = new System.Windows.Forms.Timer { Interval = 250 }; tm.Tick += (a, b) => Info.Text = I18n.F("훑어보는 중… {0}개", n.ToString("N0")) + "  " + at; tm.Start(); MovePlan p = null; Work(ct => p = MovePlan.Make(_s, (x, k) => { at = x; n = k; }, ct), () => { tm.Dispose(); if (p == null) return; foreach (var c in p.Clashes) if (c.Kind != ClashKind.Blocked) c.Do = Ways[_all[(int)c.Kind].SelectedIndex]; _p = p; Fill(); }); }
        void Fill()
        {
            string D(long n, long t) => Kit.Size(n) + "  " + GCol.D(Vfs.Ft(t)); string root = _p.Spec.Dest.TrimEnd('\\') + "\\"; var c0 = T.Cur; var rows = _p.Stops.Select(x => new TRow(null, "⚠ " + x) { Fore = c0.Danger }).Concat(_p.Notes.Select(x => new TRow(null, "· " + x) { Fore = c0.SubText })).ToList();
            rows.AddRange(_p.Clashes.OrderBy(c => c.Kind).Take(20000).Select(c => new TRow(c, c.Dst.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? c.Dst.Substring(root.Length) : c.Dst, c.Kind == ClashKind.Different ? c.SrcSize.ToString("N0") + " B  " + GCol.D(Vfs.Ft(c.SrcTime)) : D(c.SrcSize, c.SrcTime), c.Kind == ClashKind.Different ? c.DstSize.ToString("N0") + " B  " + GCol.D(Vfs.Ft(c.DstTime)) : D(c.DstSize, c.DstTime), I18n.T(Kinds[(int)c.Kind]), c.Kind == ClashKind.Blocked ? "—" : I18n.T(WayNames[Array.IndexOf(Ways, c.Do)])) { Fore = c.Do == ConflictChoice.Overwrite ? c0.Warn : (Color?)null })); if (rows.Count == 0) rows.Add(new TRow(null, "✔ " + I18n.T("겹치는 이름이 없습니다")) { Fore = c0.Good }); _l.SetRows(rows); Sum_();
        }
        void Sum_()
        {
            var by = _p.Clashes.Where(c => c.Kind != ClashKind.Blocked).ToList(); int over = by.Count(c => c.Do == ConflictChoice.Overwrite); _sum.Text = I18n.F(_s.Op == OpKind.Move ? "이동: 파일 {0}개 · 폴더 {1}개 · {2}" : "복사: 파일 {0}개 · 폴더 {1}개 · {2}", _p.Files.ToString("N0"), _p.Folders.ToString("N0"), Kit.Size(_p.Bytes)) + "  →  " + _s.Dest + (_p.Rename ? "   (" + I18n.T("같은 디스크 — 이름만 바꿈") + ")" : _p.Free >= 0 ? "   (" + I18n.F("필요 {0} · 남음 {1}", Kit.Size(_p.Need), Kit.Size(_p.Free)) + ")" : "") + "\n" + (by.Count == 0 ? I18n.T("겹치는 이름이 없습니다") : I18n.F("겹치는 이름 {0}개: ", by.Count.ToString("N0")) + string.Join(" · ", by.GroupBy(c => c.Kind).OrderBy(g => g.Key).Select(g => I18n.T(Kinds[(int)g.Key]) + " " + g.Count().ToString("N0"))));
            Info.Text = (over > 0 ? I18n.F("되돌리기: 한 번에 됩니다. 덮어쓰는 {0}개만 되돌릴 수 없습니다.", over.ToString("N0")) : I18n.T("되돌리기: Ctrl+Z 한 번으로 모두 되돌릴 수 있습니다.")) + (by.Count > 0 ? "   " + I18n.T("줄을 두 번 누르면 할 일이 바뀝니다.") : ""); _go.Enabled = _p.Files + _p.Folders > 0 && !(_p.Need > _p.Free && _p.Free >= 0);
        }
        void Go()
        {
            if (_p == null) return; int over = _p.Clashes.Count(c => c.Do == ConflictChoice.Overwrite && c.Kind != ClashKind.Blocked); if (_p.Stops.Count > 0 && !Dialogs.Confirm(this, I18n.F("할 수 없는 것이 {0}개 있습니다. 나머지만 할까요?", _p.Stops.Count) + "\n\n" + string.Join("\n", _p.Stops.Take(6).Select(x => "· " + x)), "나머지만 하기", "취소")) return; if (over > 0 && !Dialogs.Confirm(this, I18n.F("대상의 파일 {0}개를 덮어씁니다. 덮어쓴 것은 되돌릴 수 없습니다.", over.ToString("N0")), "덮어쓰기", "취소", true)) return; Started = true; _start(_p.Ready()); Close();
        }
        public static void Open(IWin32Window o, JobSpec s, Action<JobSpec> start) => new PlanForm(s, start).Show(o);
    }
}

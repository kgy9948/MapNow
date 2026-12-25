// 파일 정보 고치기: 제목 · 태그 · 만든 이 · 설명 · 별점. 파일 안에 적히는 것이라 옆에 복사본을 만들어 고친 뒤 바꿔치기 (도중에 멈춰도 원본은 그대로)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    public static class Tags
    {
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IStore { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out Props.PKEY k); [PreserveSig] int GetValue(ref Props.PKEY k, [Out] PV v); [PreserveSig] int SetValue(ref Props.PKEY k, [In] PV v); [PreserveSig] int Commit(); }
        [StructLayout(LayoutKind.Explicit, Size = 24)] sealed class PV { [FieldOffset(0)] public ushort Vt; [FieldOffset(8)] public IntPtr P; [FieldOffset(8)] public uint U; [FieldOffset(16)] public IntPtr P2; }
        [DllImport("ole32.dll")] static extern int PropVariantClear([In, Out] PV v); [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetPropertyStoreFromParsingName(string p, IntPtr bc, int fl, ref Guid iid, out IStore s); [DllImport("propsys.dll", CharSet = CharSet.Unicode)] static extern int PSGetPropertyKeyFromName(string n, out Props.PKEY k); [DllImport("propsys.dll", CharSet = CharSet.Unicode)] static extern int InitPropVariantFromStringVector(string[] s, uint n, [Out] PV v); [DllImport("propsys.dll")] static extern int PSCoerceToCanonicalValue(ref Props.PKEY k, [In, Out] PV v);
        public static readonly (string id, string name, string title)[] Fields = { ("mtitle", "System.Title", "제목"), ("tags", "System.Keywords", "태그"), ("author", "System.Author", "만든 이"), ("comment", "System.Comment", "설명"), ("rating", "System.Rating", "별점") };
        static string Name(string id) => Fields.First(f => f.id == id).name;
        static readonly Props.Def[] Defs = Fields.Select(f => new Props.Def { Id = f.id, Name = f.name, Kind = f.id == "rating" ? 'n' : 't' }).ToArray();
        /// <summary>지금 값들 (없으면 빈 글)</summary>
        public static Dictionary<string, string> Get(string p) { var m = Vfs.Sta(() => Props.Read(p, Defs)); return Fields.ToDictionary(f => f.id, f => m.TryGetValue(f.id, out var o) ? o.ToString() : ""); }

        static void Write(string p, Dictionary<string, string> set)
        {
            var g = typeof(IStore).GUID; int hr = SHGetPropertyStoreFromParsingName(p, IntPtr.Zero, 2 /*GPS_READWRITE*/, ref g, out var s); if (hr != 0 || s == null) throw new IOException(I18n.T("이 종류의 파일에는 정보를 적을 수 없습니다."));
            try
            {
                foreach (var kv in set)
                {
                    if (PSGetPropertyKeyFromName(Name(kv.Key), out var k) != 0) throw new IOException(kv.Key); var v = new PV(); try
                    {
                        var tx = kv.Value.Trim(); if (tx.Length > 0) { if (kv.Key == "rating") { if (!uint.TryParse(tx, out uint n) || n > 99) throw new IOException(I18n.T("별점은 0 – 5 입니다.")); if (n > 0) { v.Vt = 19; v.U = n; } } else { var parts = kv.Key == "tags" || kv.Key == "author" ? tx.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToArray() : new[] { tx }; if (parts.Length > 0) { Marshal.ThrowExceptionForHR(InitPropVariantFromStringVector(parts, (uint)parts.Length, v)); Marshal.ThrowExceptionForHR(PSCoerceToCanonicalValue(ref k, v)); } } }
                        hr = s.SetValue(ref k, v); if (hr < 0) throw new IOException(I18n.F("이 파일에는 '{0}' 을(를) 적을 수 없습니다.", I18n.T(Fields.First(f => f.id == kv.Key).title)));
                    }
                    finally { PropVariantClear(v); }
                }
                hr = s.Commit(); if (hr < 0) throw new IOException(I18n.T("이 종류의 파일에는 정보를 적을 수 없습니다.") + " 0x" + hr.ToString("X"));
            }
            finally { Marshal.FinalReleaseComObject(s); }
        }
        /// <summary>(시험용) 바꿔치기 바로 앞에서 부름</summary>
        internal static Action<string> Before;
        /// <summary>파일 하나를 고침. 원본이 그 사이 바뀌었으면 그만둠. 수정한 날짜는 고른 대로. 돌려주는 값 = 바꾸기 전 값</summary>
        public static Dictionary<string, string> Set(string p, Dictionary<string, string> set, bool keepTime = true)
        {
            if (!Native.Stat(p, out var a)) throw new IOException(I18n.F("찾을 수 없음: {0}", p)); if (Cloud.Online(a.Attr)) throw new IOException(I18n.T("온라인에만 있는 파일입니다. 먼저 내려받아 주세요.")); if ((a.Attr & Native.A_READONLY) != 0) throw new IOException(I18n.T("읽기 전용 파일입니다.")); var was = Get(p); var ch = set.Where(x => was[x.Key] != x.Value.Trim()).ToDictionary(x => x.Key, x => x.Value); if (ch.Count == 0) return null;
            string dir = Path.GetDirectoryName(p), tmp = Path.Combine(dir, "~" + Guid.NewGuid().ToString("N").Substring(0, 10) + Path.GetExtension(p)); try
            {
                if (!Native.CopyFileExW(Native.L(p), Native.L(tmp), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1)) throw Native.Err(null, p); Vfs.Sta(() => { Write(tmp, ch); return 0; });
                // 적은 것이 정말 들어갔는지, 파일이 비지 않았는지 다시 읽어 확인
                var now = Get(tmp); foreach (var c in ch) if (c.Key == "rating" ? Stars(now[c.Key]) != Stars(c.Value.Trim()) : Norm(now[c.Key]) != Norm(c.Value)) throw new IOException(I18n.F("이 파일에는 '{0}' 을(를) 적을 수 없습니다.", I18n.T(Fields.First(f => f.id == c.Key).title))); if (!Native.Stat(tmp, out var t) || ((long)t.SizeHigh << 32 | t.SizeLow) == 0 && (a.SizeLow | a.SizeHigh) != 0) throw new IOException(I18n.T("쓰기 실패"));
                Before?.Invoke(p); if (!Native.Stat(p, out var b) || b.Written != a.Written || b.SizeLow != a.SizeLow || b.SizeHigh != a.SizeHigh) throw new IOException(I18n.T("고치는 동안 파일이 바뀌어 그만두었습니다."));
                using (var h = Native.CreateFileW(Native.L(tmp), Native.FILE_WRITE_ATTRIBUTES, 7, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero)) if (!h.IsInvalid) Native.SetBasic(h, a.Created, 0, keepTime ? a.Written : 0, 0); if (!ReplaceFileW(Native.L(p), Native.L(tmp), null, 2 /*권한을 못 옮겨도 계속*/, IntPtr.Zero, IntPtr.Zero)) throw Native.Err(null, p); tmp = null; return ch.Keys.ToDictionary(k => k, k => was[k]);
            }
            finally { if (tmp != null && Native.Exists(p)) Native.DeleteFileW(Native.L(tmp)); }   // 바꿔치기가 반쯤 실패해 원래 이름이 비었으면 남은 하나를 지우지 않음
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ReplaceFileW(string a, string b, string bak, int fl, IntPtr x, IntPtr y);
        internal static bool Same(string id, string a, string b) => id == "rating" ? Stars(a) == Stars(b.Trim()) : Norm(a) == Norm(b);
        static string Norm(string s) => string.Join(";", s.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0));
        static string Stars(string r) => int.TryParse(r, out int n) && n > 0 ? (n >= 99 ? 5 : n >= 75 ? 4 : n >= 50 ? 3 : n >= 25 ? 2 : 1).ToString() : "0"; static string Raw(int stars) => new[] { "", "1", "25", "50", "75", "99" }[Math.Max(0, Math.Min(5, stars))];

        public static Job Apply(IList<string> l, Dictionary<string, string> set, bool keepTime, string from) => Ops.Run(I18n.T("정보 고치기") + " · " + (l.Count == 1 ? Path.GetFileName(l[0]) : I18n.F("{0}개 항목", l.Count)), l, from, job =>
        {
            job.TotalFiles = l.Count; job.ScanDone = true; var done = new List<(string p, Dictionary<string, string> was, Dictionary<string, string> now)>(); try { foreach (var p in l) { job.Wait(); job.Current = p; try { var w = Set(p, set, keepTime); if (w != null) done.Add((p, w, w.Keys.ToDictionary(k => k, k => set[k]))); job.DoneFiles++; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is COMException) { Ops.Fail(job, p, ex); } } }
            finally { UndoLog.Tagged(done); }
        }, from);

        public static void Open(Fm f)
        {
            var l = f.Act.Grid.Targets().Where(v => !v.Dir && Vfs.KindOf(v.Path) == Place.Local).ToList(); if (l.Count == 0) return; var cur = l.Take(200).Select(v => Get(v.Path)).ToList(); string Same(string id) { var x = cur.Select(c => id == "rating" ? Stars(c[id]) : c[id]).Distinct().ToList(); return x.Count == 1 ? x[0] : null; } var box = new Dictionary<string, TInput>(); TCombo star = null; TCheck keep = null; string mix = I18n.T("(서로 다름 — 그대로 둠)");
            if (Dialogs.Custom(f.Host, "정보 고치기", (l.Count == 1 ? l[0].Name : I18n.F("{0}개 파일", l.Count)) + "\n" + I18n.T("파일 안에 적힙니다. 되돌리기(Ctrl+Z)로 앞의 값으로 돌릴 수 있습니다."), new[] { "저장", "취소" }, b =>
            {
                foreach (var (id, _, title) in Fields.Where(x => x.id != "rating")) { b.Body.Controls.Add(L.Text(I18n.T(title) + (id == "tags" || id == "author" ? "  (" + I18n.T("여럿이면 ; 로 나눔") + ")" : ""), true)); var i = new TInput(460) { Text = Same(id) ?? mix }; box[id] = i; b.Body.Controls.Add(i); }
                b.Body.Controls.Add(L.Text(I18n.T("별점"), true)); star = new TCombo(220, new object[] { I18n.T("없음"), "★", "★★", "★★★", "★★★★", "★★★★★" }.Concat(Same("rating") == null ? new object[] { mix } : new object[0]).ToArray()) { SelectedIndex = Same("rating") is string s ? int.Parse(s) : 6 }; b.Body.Controls.Add(star); keep = new TCheck("수정한 날짜는 그대로") { Checked = true, Margin = new Padding(0, T.Dpi(8), 0, 0) }; b.Body.Controls.Add(keep);
            }, 540) != 0) return;
            var set = new Dictionary<string, string>(); foreach (var kv in box) if (kv.Value.Text != mix && kv.Value.Text.Trim() != (Same(kv.Key) ?? "\0")) set[kv.Key] = kv.Value.Text.Trim(); if (star.SelectedIndex < 6 && star.SelectedIndex.ToString() != Same("rating")) set["rating"] = Raw(star.SelectedIndex); if (set.Count == 0) return; Apply(l.Select(v => v.Path).ToList(), set, keep.Checked, f.Act.Loc);
        }
    }
}

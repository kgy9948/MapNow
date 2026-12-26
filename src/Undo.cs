// 되돌리기 · 다시 하기: 복사 · 이동 · 이름 바꾸기 · 새로 만들기 · 휴지통으로 지우기. 되돌릴 때도 아무것도 완전히 지우지 않음 (복사본은 휴지통으로)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NowKit;

namespace MapNow
{
    /// <summary>작업이 새로 만든 것 하나 (맨 위 것만: 새로 만든 폴더 안은 폴더 하나로 치고 개수만 셈)</summary>
    public sealed class Top { public string From, To; public bool Dir; public long Files, Folders; }
    /// <summary>작업이 실제로 만든 것 · 옮긴 것</summary>
    public sealed class Trace
    {
#if LINUX
        const char Sep = '/'; static readonly StringComparer Same = StringComparer.Ordinal;
#else
        const char Sep = '\\'; static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;
#endif
        const int Max = 100_000; readonly Dictionary<string, Top> _in = new Dictionary<string, Top>(Same); public readonly List<(string from, string to)> Moved = new List<(string, string)>(); public readonly List<Top> Made = new List<Top>(); public int Lost, Twins; public bool Full; /// <summary>대상에 이미 있던 똑같은 것이라 원본만 지움</summary>
        public void Twin() { lock (_in) Twins++; }
        static string Up(string p) { int i = p.LastIndexOf(Sep); return i < 0 ? "" : p.Substring(0, i); }
        public void Dir(string src, string dst) { lock (_in) { if (_in.TryGetValue(Up(dst), out var t)) t.Folders++; else { t = new Top { From = src, To = dst, Dir = true }; if (Made.Count >= Max) Full = true; else Made.Add(t); } _in[dst] = t; } }
        public void File(string src, string dst, bool over) { lock (_in) { if (over) { Lost++; return; } if (_in.TryGetValue(Up(dst), out var t)) t.Files++; else if (Made.Count >= Max) Full = true; else Made.Add(new Top { From = src, To = dst }); } }
        public void Move(string src, string dst, bool over = false) { lock (_in) { if (over) { Lost++; return; } if (_in.TryGetValue(Up(dst), out var t)) t.Files++; else if (Moved.Count >= Max) Full = true; else Moved.Add((src, dst)); } }
        public bool Any => !Full && Moved.Count + Made.Count > 0;
    }

    public sealed class UndoItem
    {
        public string Title; public DateTime Time = DateTime.Now; internal Func<Action<string>, List<string>> Back, Again; internal string[] Touch = new string[0]; public string Warn; public bool Dead => Back == null;
        public override string ToString() => Title;
    }

#if !LINUX
    public static class UndoLog
    {
        static readonly List<UndoItem> _u = new List<UndoItem>(), _r = new List<UndoItem>(); public static event Action Changed; const int Keep = 50; static int _busy; static long _did; public static bool Busy => _busy != 0;
        public static UndoItem Next { get { lock (_u) return _u.LastOrDefault(); } } public static UndoItem Redo { get { lock (_u) return _r.LastOrDefault(); } } public static List<UndoItem> All() { lock (_u) return Enumerable.Reverse(_u).ToList(); } public static void Clear() { lock (_u) { _u.Clear(); _r.Clear(); } Changed?.Invoke(); }
        static void Push(UndoItem i) { lock (_u) { _u.Add(i); if (_u.Count > Keep) _u.RemoveAt(0); _r.Clear(); } Changed?.Invoke(); }
        static string Name(string p) => Path.GetFileName(p.TrimEnd('\\')); static string Few(IList<string> l) => l.Count == 1 ? Name(l[0]) : I18n.F("{0}개 항목", l.Count); static string[] Dirs(IEnumerable<string> l) => l.Select(p => Path.GetDirectoryName(p)).Where(d => d != null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        // ── 적기 ──
        /// <summary>끝난 작업을 되돌릴 수 있게 적음 (취소했거나 일부 실패해도 이미 한 만큼)</summary>
        public static void Watch(Job j)
        {
            if (j.Spec.Runner != null) return; j.Finished += x =>
            {
                var t = x.Trace; bool mv = x.Spec.Op == OpKind.Move; string what = I18n.T(mv ? "이동" : "복사") + " · "; if (!t.Any) { if (t.Lost > 0 || t.Twins > 0 || t.Full) Block(what + Few(x.Spec.Sources)); return; }
                var end = DateTime.UtcNow; var made = mv ? new List<Top>() : t.Made.ToList(); var pairs = t.Moved.Concat(mv ? t.Made.Select(m => (m.From, m.To)) : new (string, string)[0]).ToList(); var gone = mv ? x.Spec.Sources.Where(q => !Native.Exists(q)).ToList() : new List<string>(); var all = pairs.Select(p => p.Item2).Concat(made.Select(m => m.To)).ToList();
                Push(new UndoItem { Title = what + Few(all), Touch = Dirs(all.Concat(pairs.Select(p => p.Item1))), Warn = t.Lost + t.Twins == 0 ? null : string.Join(" ", new[] { t.Lost > 0 ? I18n.F("덮어쓴 파일 {0}개는 되돌릴 수 없습니다.", t.Lost) : null, t.Twins > 0 ? I18n.F("대상에 똑같은 것이 이미 있어 원본만 지운 {0}개는 돌아오지 않습니다 (대상에 그대로 있음).", t.Twins) : null }.Where(w => w != null)), Back = say => made.Count > 0 ? Away(made, end) : MoveAll(pairs.Select(p => (p.Item2, p.Item1)), say), Again = say => { if (made.Count > 0) return CopyAll(made.Select(m => (m.From, m.To)), say); var bad = MoveAll(pairs, say); foreach (var g in gone) Prune(g); return bad; } });
            };
        }
        /// <summary>되돌릴 수 없는 일을 했음: 그 뒤에 누른 '되돌리기' 가 말없이 더 앞의 일을 되돌리지 않게</summary>
        public static void Block(string title) { lock (_u) if (_u.Count > 0 && _u[_u.Count - 1].Dead) _u.RemoveAt(_u.Count - 1); Push(new UndoItem { Title = title }); }
        /// <summary>되돌릴 수 없는 것들을 목록 끝에서 치움</summary>
        public static void Unblock() { lock (_u) while (_u.Count > 0 && _u[_u.Count - 1].Dead) _u.RemoveAt(_u.Count - 1); Changed?.Invoke(); }
        public static UndoItem Real { get { lock (_u) return _u.LastOrDefault(x => !x.Dead); } }

        /// <summary>폴더 안의 파일 · 폴더 수와, 그 뒤에 고쳐진 파일이 있는지 (못 읽으면 고쳐진 것으로 침)</summary>
        static (long files, long folders, bool newer) Look(string dir, DateTime end)
        {
            long f = 0, d = 0, lim = end.AddSeconds(2).ToFileTimeUtc(); bool n = false; var st = new Stack<string>(); st.Push(dir); try { while (st.Count > 0) { var q = st.Pop(); foreach (var x in Native.List(q)) if ((x.Attr & Native.A_DIR) != 0) { d++; if (!Native.IsLink(x)) st.Push(q + "\\" + x.Name); } else { f++; if (x.Written > lim) n = true; } } } catch (IOException) { n = true; } return (f, d, n);
        }
        static bool Touched(Top t, DateTime end) { if (t.Dir) { if (Native.IsLink(t.To)) return true; var (f, d, n) = Look(t.To, end); return n || f != t.Files || d != t.Folders; } return !Native.Stat(t.To, out var s) || s.Written > end.AddSeconds(2).ToFileTimeUtc(); }
        /// <summary>만든 것을 휴지통으로. 그 뒤에 고쳤거나 무엇을 더 넣은 것은 그대로 둠</summary>
        static List<string> Away(IEnumerable<Top> l, DateTime end) { var bad = new List<string>(); var go = new List<string>(); foreach (var t in l) if (!Native.Exists(t.To)) bad.Add(I18n.F("찾을 수 없음: {0}", t.To)); else if (Touched(t, end)) bad.Add(I18n.F("그 뒤에 바뀌어 그대로 두었습니다: {0}", t.To)); else go.Add(t.To); bad.AddRange(Trash(go)); return bad; }
        /// <summary>빈 폴더만 안쪽부터 지움 (파일이 있으면 그대로)</summary>
        static void Prune(string dir) { if (!Native.IsDir(dir)) return; try { foreach (var d in Native.List(dir).Where(x => (x.Attr & Native.A_DIR) != 0 && (x.Attr & Native.A_REPARSE) == 0).ToList()) Prune(dir + "\\" + d.Name); } catch (IOException) { return; } Native.RemoveDirectoryW(Native.L(dir)); }
        public static void Renamed(IList<(string from, string to)> l) { if (l.Count == 0) return; var c = l.ToList(); Push(new UndoItem { Title = I18n.T("이름 바꾸기") + " · " + (c.Count == 1 ? Name(c[0].from) + " → " + Name(c[0].to) : I18n.F("{0}개 항목", c.Count)), Touch = Dirs(c.Select(x => x.from)), Back = say => Names_(c.Select(x => (x.to, x.from))), Again = say => Names_(c) }); }
        /// <summary>같은 폴더 안의 이름 바꾸기 (서로 맞바꾼 이름도 되도록 두 번에 나눠)</summary>
        static List<string> Names_(IEnumerable<(string from, string to)> l) { var bad = new List<string>(); var ok = new List<(string, string)>(); foreach (var (a, b) in l) if (Native.Exists(a)) ok.Add((a, Path.GetFileName(b))); else bad.Add(I18n.F("찾을 수 없음: {0}", a)); _did += NameTool.Run(ok, bad).Count; return bad; }
        public static void Made(params string[] l)
        {
            if (l.Length == 0) return; var end = DateTime.UtcNow; var when = end; var c = l.Select(p => { var t = new Top { To = p, Dir = Native.IsDir(p) }; if (t.Dir && !Native.IsLink(p)) (t.Files, t.Folders, _) = Look(p, end); return t; }).ToList(); var ps = l.ToList(); var size = c.Select(t => !t.Dir && Native.Stat(t.To, out var s) ? (s.Written, s.SizeLow) : (0L, 0u)).ToList();
            Push(new UndoItem { Title = I18n.T("새로 만들기") + " · " + Few(ps), Touch = Dirs(ps), Back = say => { var bad = new List<string>(); var go = new List<string>(); for (int i = 0; i < c.Count; i++) { var t = c[i]; if (!Native.Exists(t.To)) bad.Add(I18n.F("찾을 수 없음: {0}", t.To)); else if (t.Dir && !Native.IsLink(t.To) ? Touched(t, end) : !t.Dir && (!Native.Stat(t.To, out var s) || (s.Written, s.SizeLow) != size[i])) bad.Add(I18n.F("그 뒤에 바뀌어 그대로 두었습니다: {0}", t.To)); else go.Add(t.To); } when = DateTime.UtcNow; bad.AddRange(Trash(go)); return bad; }, Again = say => { _did += Bin.Restore(ps, when, out var bad); return bad; } });
        }
        public static void Deleted(IList<string> l, DateTime when) { if (l.Count == 0) return; var c = l.ToList(); Push(new UndoItem { Title = I18n.T("지우기") + " · " + Few(c), Touch = Dirs(c), Back = say => { _did += Bin.Restore(c, when, out var bad); return bad; }, Again = say => { when = DateTime.UtcNow; return Trash(c); } }); }

        /// <summary>파일 정보(태그 …)를 고침. 그 뒤에 다시 고친 파일은 그대로 둠</summary>
        public static void Tagged(IList<(string p, Dictionary<string, string> was, Dictionary<string, string> now)> l)
        {
            if (l.Count == 0) return; var c = l.ToList(); List<string> To(bool back) { var bad = new List<string>(); foreach (var (p, was, now) in c) { var want = back ? was : now; var have = back ? now : was; try { if (!Native.Exists(p)) { bad.Add(I18n.F("찾을 수 없음: {0}", p)); continue; } var cur = Tags.Get(p); if (have.Any(kv => Tags.Same(kv.Key, cur[kv.Key], kv.Value) == false)) { bad.Add(I18n.F("그 뒤에 바뀌어 그대로 두었습니다: {0}", p)); continue; } Tags.Set(p, want); _did++; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Runtime.InteropServices.COMException) { bad.Add(Name(p) + ": " + ex.Message); } } return bad; }
            Push(new UndoItem { Title = I18n.T("정보 고치기") + " · " + Few(c.Select(x => x.p).ToList()), Touch = Dirs(c.Select(x => x.p)), Back = say => To(true), Again = say => To(false) });
        }

        // ── 하기 ──
        /// <summary>하나를 되돌림 (기본 = 마지막). 뒤 스레드에서 부름. 못 한 것들의 까닭을 돌려줌</summary>
        public static List<string> Undo(UndoItem i, Action<string> say = null) => Go(i ?? Next, true, say); public static List<string> Again(Action<string> say = null) => Go(Redo, false, say);
        static List<string> Go(UndoItem i, bool back, Action<string> say)
        {
            if (i == null) return new List<string>(); if (i.Dead) { lock (_u) _u.Remove(i); Changed?.Invoke(); return new List<string> { I18n.T("되돌릴 수 없는 일입니다.") }; } if (Interlocked.Exchange(ref _busy, 1) == 1) throw new IOException(I18n.T("다른 되돌리기가 끝난 뒤에 해 주세요."));
            try
            {
                _did = 0; List<string> bad; try { bad = (back ? i.Back : i.Again)(say ?? (s => { })); } catch (Exception ex) { bad = new List<string> { ex.GetBaseException().Message }; }
                if (bad.Count > 0 && _did == 0) { OpLog.Add(I18n.T("되돌리지 못함") + ": " + i.Title + " — " + bad[0], true); return bad; }   // 하나도 못 했으면(드라이브가 없음 등) 목록에 그대로 두어 다시 할 수 있게
                lock (_u) { if (back) { _u.Remove(i); _r.Add(i); } else { _r.Remove(i); _u.Add(i); } }
                if (back && i.Warn != null) bad.Add(i.Warn); OpLog.Add(I18n.T(back ? "되돌림" : "다시 함") + ": " + i.Title + (bad.Count > 0 ? " — " + bad[0] : ""), bad.Count > 0); Ops.Touch(i.Touch); Changed?.Invoke(); return bad;
            }
            finally { _busy = 0; }
        }
        static List<string> MoveAll(IEnumerable<(string from, string to)> l, Action<string> say) { var bad = new List<string>(); var twin = new List<string>(); var tops = new List<string>(); foreach (var (a, b) in l) { Move1(a, b, bad, twin, say); tops.Add(a); } if (twin.Count > 0) { bad.AddRange(Trash(twin)); foreach (var t in tops) Prune(t); } return bad; }
        /// <summary>하나를 옮김. 폴더가 양쪽에 다 있으면(중간에 멈춘 이동) 안의 것끼리 합치고, 있는 파일은 절대 덮어쓰지 않음. 양쪽에 똑같은 파일이 있으면 한쪽은 남은 복사본이라 휴지통으로</summary>
        static void Move1(string a, string b, List<string> bad, List<string> twin, Action<string> say)
        {
            say(a); if (!Native.Stat(a, out var sa)) { bad.Add(I18n.F("찾을 수 없음: {0}", a)); return; } bool same = string.Equals(a, b, StringComparison.OrdinalIgnoreCase), da = (sa.Attr & Native.A_DIR) != 0;
            if (!same && Native.Stat(b, out var sb))
            {
                bool db = (sb.Attr & Native.A_DIR) != 0; if (da && db && !Native.IsLink(a) && !Native.IsLink(b)) { List<Native.WIN32_FIND_DATA> k; try { k = Native.List(a).ToList(); } catch (IOException ex) { bad.Add(ex.Message); return; } foreach (var d in k) Move1(a + "\\" + d.Name, b + "\\" + d.Name, bad, twin, say); Native.RemoveDirectoryW(Native.L(a)); return; }
                if (!da && !db && sa.SizeLow == sb.SizeLow && sa.SizeHigh == sb.SizeHigh && Math.Abs(sa.Written - sb.Written) <= 20_000_000 && !Native.SameId(a, b)) { twin.Add(a); return; } bad.Add(I18n.F("이미 있음: {0}", b)); return;
            }
            string dir = Path.GetDirectoryName(b); if (!Native.IsDir(dir)) try { MakeDirs(dir); } catch (Exception ex) { bad.Add(ex.Message); return; } if (Native.MoveFileExW(Native.L(a), Native.L(b), 0)) { _did++; return; } int e = System.Runtime.InteropServices.Marshal.GetLastWin32Error(); if (e != Native.ERROR_NOT_SAME_DEVICE) { bad.Add(Native.Err(null, a, e).Message); return; }
            // 다른 디스크: 엔진으로 옆 임시 폴더에 옮긴 뒤 이름을 맞춤 (자리에 같은 이름이 없음을 위에서 확인)
            string tmp = Path.Combine(dir, ".swifthaul-" + Guid.NewGuid().ToString("N").Substring(0, 8)); try
            {
                if (!Native.CreateDirectoryW(Native.L(tmp), IntPtr.Zero)) throw Native.Err(null, tmp); var j = new Job(new JobSpec { Op = OpKind.Move, Sources = { a }, Dest = tmp, Conflict = Conflict.Skip }); Engine.Execute(j); if (j.Failed.Count > 0) bad.Add(j.Failed[0].Src + ": " + j.Failed[0].Error); foreach (var x in Native.List(tmp).ToList()) { if (!Native.MoveFileExW(Native.L(tmp + "\\" + x.Name), Native.L(b), 0)) throw Native.Err(null, b); _did++; } Native.RemoveDirectoryW(Native.L(tmp));
            }
            catch (Exception ex) { if (!Native.RemoveDirectoryW(Native.L(tmp)) && Native.Exists(tmp)) bad.Add(ex.Message + " (" + tmp + ")"); else bad.Add(ex.Message); }
        }
        static void MakeDirs(string d) { if (Native.IsDir(d)) return; var up = Path.GetDirectoryName(d); if (up == null) throw new IOException(I18n.F("찾을 수 없음: {0}", d)); MakeDirs(up); if (!Native.CreateDirectoryW(Native.L(d), IntPtr.Zero) && !Native.IsDir(d)) throw Native.Err(null, d); }
        static List<string> CopyAll(IEnumerable<(string from, string to)> l, Action<string> say) { var bad = new List<string>(); foreach (var g in l.GroupBy(x => (Path.GetDirectoryName(x.to), string.Equals(Name(x.from), Name(x.to), StringComparison.OrdinalIgnoreCase)))) { say(g.Key.Item1); var src = g.Select(x => x.from).Where(Native.Exists).ToList(); if (src.Count < g.Count()) bad.Add(I18n.T("원본이 없어진 것은 건너뜀")); if (src.Count == 0) continue; var j = new Job(new JobSpec { Sources = src, Dest = g.Key.Item1, Conflict = g.Key.Item2 ? Conflict.Skip : Conflict.Rename }); Engine.Execute(j); _did += j.DoneFiles - j.SkippedFiles + j.Trace.Made.Count; bad.AddRange(j.Failed.Select(f => f.Error)); } return bad; }
        /// <summary>휴지통으로 (휴지통이 없는 곳이면 지우지 않고 알림)</summary>
        static List<string> Trash(IEnumerable<string> l) { var bad = new List<string>(); var items = ClipX.Items(l.Where(Native.Exists)); foreach (var g in items.GroupBy(i => Bin.Has(i.Path)).ToList()) if (!g.Key) bad.Add(I18n.F("휴지통이 없는 곳이라 그대로 두었습니다: {0}", g.First().Path)); else { var j = new Job(new JobSpec { Title = "undo" }); Ops.Recycle(g.ToList(), j, false); _did += j.DoneFiles; bad.AddRange(j.Failed.Select(f => f.Error)); } return bad; }
    }
#endif
}

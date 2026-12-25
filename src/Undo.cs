// 되돌리기 · 다시 하기: 복사 · 이동 · 이름 바꾸기 · 새로 만들기 · 휴지통으로 지우기. 되돌릴 때도 아무것도 완전히 지우지 않음 (복사본은 휴지통으로)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NowKit;

namespace MapNow
{
    /// <summary>작업이 실제로 만든 것 · 옮긴 것 (맨 위 것만: 새로 만든 폴더 안은 폴더 하나로)</summary>
    public sealed class Trace
    {
        const int Max = 100_000; readonly HashSet<string> _dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase); public readonly List<(string from, string to)> Moved = new List<(string, string)>(), Made = new List<(string, string)>(); public int Lost; public bool Full;
        static string Up(string p) { int i = p.LastIndexOf('\\'); return i < 0 ? "" : p.Substring(0, i); }
        public void Dir(string src, string dst) { lock (_dirs) { bool inside = _dirs.Contains(Up(dst)); _dirs.Add(dst); if (!inside) Add(Made, src, dst); } }
        public void File(string src, string dst, bool over) { lock (_dirs) { if (over) { Lost++; return; } if (!_dirs.Contains(Up(dst))) Add(Made, src, dst); } }
        public void Move(string src, string dst, bool over = false) { lock (_dirs) { if (over) { Lost++; return; } if (!_dirs.Contains(Up(dst))) Add(Moved, src, dst); } }
        void Add(List<(string, string)> l, string a, string b) { if (l.Count >= Max) Full = true; else l.Add((a, b)); }
        public bool Any => !Full && Moved.Count + Made.Count > 0;
    }

    public sealed class UndoItem
    {
        public string Title; public DateTime Time = DateTime.Now; internal Func<Action<string>, List<string>> Back, Again; internal string[] Touch = new string[0]; public bool Done; public string Warn;
        public override string ToString() => Title;
    }

    public static class UndoLog
    {
        static readonly List<UndoItem> _u = new List<UndoItem>(), _r = new List<UndoItem>(); public static event Action Changed; const int Keep = 50; static int _busy; public static bool Busy => _busy != 0;
        public static UndoItem Next { get { lock (_u) return _u.LastOrDefault(); } } public static UndoItem Redo { get { lock (_u) return _r.LastOrDefault(); } } public static List<UndoItem> All() { lock (_u) return Enumerable.Reverse(_u).ToList(); } public static void Clear() { lock (_u) { _u.Clear(); _r.Clear(); } Changed?.Invoke(); }
        static void Push(UndoItem i) { lock (_u) { _u.Add(i); if (_u.Count > Keep) _u.RemoveAt(0); _r.Clear(); } Changed?.Invoke(); }
        static string Name(string p) => Path.GetFileName(p.TrimEnd('\\')); static string Few(IList<string> l) => l.Count == 1 ? Name(l[0]) : I18n.F("{0}개 항목", l.Count); static string[] Dirs(IEnumerable<string> l) => l.Select(p => Path.GetDirectoryName(p)).Where(d => d != null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        // ── 적기 ──
        /// <summary>끝난 작업을 되돌릴 수 있게 적음 (취소했거나 일부 실패해도 이미 한 만큼)</summary>
        public static void Watch(Job j) { if (j.Spec.Runner != null) return; j.Finished += x => { var t = x.Trace; if (!t.Any) return; bool mv = x.Spec.Op == OpKind.Move; var pairs = t.Moved.Concat(mv ? t.Made : new List<(string, string)>()).ToList(); var gone = mv ? x.Spec.Sources.Where(q => !Native.Exists(q)).ToList() : new List<string>(); var made = mv ? new List<(string from, string to)>() : t.Made.ToList(); var all = pairs.Select(p => p.Item2).Concat(made.Select(m => m.to)).ToList(); Push(new UndoItem { Title = I18n.T(mv ? "이동" : "복사") + " · " + Few(all), Touch = Dirs(all.Concat(pairs.Select(p => p.Item1))), Warn = t.Lost > 0 ? I18n.F("덮어쓴 파일 {0}개는 되돌릴 수 없습니다.", t.Lost) : null, Back = say => made.Count > 0 ? Trash(made.Select(m => m.to)) : MoveAll(pairs.Select(p => (p.Item2, p.Item1)), say), Again = say => { if (made.Count > 0) return CopyAll(made, say); var bad = MoveAll(pairs, say); foreach (var g in gone) Prune(g); return bad; } }); }; }
        /// <summary>빈 폴더만 안쪽부터 지움 (파일이 있으면 그대로)</summary>
        static void Prune(string dir) { if (!Native.IsDir(dir)) return; try { foreach (var d in Native.List(dir).Where(x => (x.Attr & Native.A_DIR) != 0 && (x.Attr & Native.A_REPARSE) == 0).ToList()) Prune(dir + "\\" + d.Name); } catch (IOException) { return; } Native.RemoveDirectoryW(Native.L(dir)); }
        public static void Renamed(IList<(string from, string to)> l) { if (l.Count == 0) return; var c = l.ToList(); Push(new UndoItem { Title = I18n.T("이름 바꾸기") + " · " + (c.Count == 1 ? Name(c[0].from) + " → " + Name(c[0].to) : I18n.F("{0}개 항목", c.Count)), Touch = Dirs(c.Select(x => x.from)), Back = say => Names_(c.Select(x => (x.to, x.from))), Again = say => Names_(c) }); }
        /// <summary>같은 폴더 안의 이름 바꾸기 (서로 맞바꾼 이름도 되도록 두 번에 나눠)</summary>
        static List<string> Names_(IEnumerable<(string from, string to)> l) { var bad = new List<string>(); var ok = new List<(string, string)>(); foreach (var (a, b) in l) if (Native.Exists(a)) ok.Add((a, Path.GetFileName(b))); else bad.Add(I18n.F("찾을 수 없음: {0}", a)); NameTool.Run(ok, bad); return bad; }
        public static void Made(params string[] l) { var c = l.ToList(); var dir = c.Select(Native.IsDir).ToList(); Push(new UndoItem { Title = I18n.T("새로 만들기") + " · " + Few(c), Touch = Dirs(c), Back = say => Trash(c), Again = say => { Bin.Restore(c, DateTime.MinValue, out var bad); return bad; } }); }
        public static void Deleted(IList<string> l, DateTime when) { if (l.Count == 0) return; var c = l.ToList(); Push(new UndoItem { Title = I18n.T("지우기") + " · " + Few(c), Touch = Dirs(c), Back = say => { Bin.Restore(c, when, out var bad); return bad; }, Again = say => { when = DateTime.UtcNow; return Trash(c); } }); }

        // ── 하기 ──
        /// <summary>하나를 되돌림 (기본 = 마지막). 뒤 스레드에서 부름. 못 한 것들의 까닭을 돌려줌</summary>
        public static List<string> Undo(UndoItem i, Action<string> say = null) => Go(i ?? Next, true, say); public static List<string> Again(Action<string> say = null) => Go(Redo, false, say);
        static List<string> Go(UndoItem i, bool back, Action<string> say)
        {
            if (i == null) return new List<string>(); if (Interlocked.Exchange(ref _busy, 1) == 1) throw new IOException(I18n.T("다른 되돌리기가 끝난 뒤에 해 주세요."));
            try
            {
                List<string> bad; try { bad = (back ? i.Back : i.Again)(say ?? (s => { })); } catch (Exception ex) { bad = new List<string> { ex.GetBaseException().Message }; } lock (_u) { if (back) { _u.Remove(i); _r.Add(i); } else { _r.Remove(i); _u.Add(i); } }
                if (back && i.Warn != null) bad.Add(i.Warn); OpLog.Add(I18n.T(back ? "되돌림" : "다시 함") + ": " + i.Title + (bad.Count > 0 ? " — " + bad[0] : ""), bad.Count > 0); Ops.Touch(i.Touch); Changed?.Invoke(); return bad;
            }
            finally { _busy = 0; }
        }
        static List<string> MoveAll(IEnumerable<(string from, string to)> l, Action<string> say)
        {
            var bad = new List<string>(); foreach (var (a, b) in l)
            {
                say(a); if (!Native.Exists(a)) { bad.Add(I18n.F("찾을 수 없음: {0}", a)); continue; } bool same = string.Equals(a, b, StringComparison.OrdinalIgnoreCase); if (!same && Native.Exists(b)) { bad.Add(I18n.F("이미 있음: {0}", b)); continue; }
                string dir = Path.GetDirectoryName(b); if (!Native.IsDir(dir)) try { Directory.CreateDirectory(dir); } catch (Exception ex) { bad.Add(ex.Message); continue; } if (Native.MoveFileExW(Native.L(a), Native.L(b), 0)) continue; int e = System.Runtime.InteropServices.Marshal.GetLastWin32Error(); if (e != 17 /*다른 디스크*/) { bad.Add(Native.Err(null, a, e).Message); continue; }
                // 다른 디스크: 엔진으로 옮긴 뒤 이름을 맞춤 (자리에 같은 이름이 없음을 위에서 확인)
                string tmp = Path.Combine(dir, ".swifthaul-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(tmp); try { var j = new Job(new JobSpec { Op = OpKind.Move, Sources = { a }, Dest = tmp, Conflict = Conflict.Skip }); Engine.Execute(j); if (j.Failed.Count > 0) { bad.Add(j.Failed[0].Error); } foreach (var x in Directory.GetFileSystemEntries(tmp)) if (!Native.MoveFileExW(Native.L(x), Native.L(b), 0)) throw Native.Err(null, b); Directory.Delete(tmp); } catch (Exception ex) { bad.Add(ex.Message + " (" + tmp + ")"); }
            }
            return bad;
        }
        static List<string> CopyAll(IEnumerable<(string from, string to)> l, Action<string> say) { var bad = new List<string>(); foreach (var g in l.GroupBy(x => (Path.GetDirectoryName(x.to), string.Equals(Name(x.from), Name(x.to), StringComparison.OrdinalIgnoreCase)))) { say(g.Key.Item1); var src = g.Select(x => x.from).Where(Native.Exists).ToList(); if (src.Count < g.Count()) bad.Add(I18n.T("원본이 없어진 것은 건너뜀")); if (src.Count == 0) continue; var j = new Job(new JobSpec { Sources = src, Dest = g.Key.Item1, Conflict = g.Key.Item2 ? Conflict.Skip : Conflict.Rename }); Engine.Execute(j); bad.AddRange(j.Failed.Select(f => f.Error)); } return bad; }
        /// <summary>휴지통으로 (휴지통이 없는 곳이면 지우지 않고 알림)</summary>
        static List<string> Trash(IEnumerable<string> l) { var bad = new List<string>(); var items = ClipX.Items(l.Where(Native.Exists)); foreach (var g in items.GroupBy(i => Bin.Has(i.Path))) if (!g.Key) bad.Add(I18n.F("휴지통이 없는 곳이라 그대로 두었습니다: {0}", g.First().Path)); else { var j = new Job(new JobSpec { Title = "undo" }); Ops.Recycle(g.ToList(), j); bad.AddRange(j.Failed.Select(f => f.Error)); } return bad; }
    }
}

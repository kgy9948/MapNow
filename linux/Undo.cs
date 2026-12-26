// 되돌리기 · 다시 하기 (리눅스). 되돌릴 때도 아무것도 완전히 지우지 않음: 복사본은 휴지통으로, 고쳤거나 무엇을 더 넣은 것은 그대로 두고 알려 줌
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NowKit;

namespace MapNow
{
    public static class UndoLog
    {
        static readonly List<UndoItem> _u = new(), _r = new(); public static event Action Changed; static int _busy; const int Keep = 50; public static bool Busy => _busy != 0;
        public static UndoItem Next { get { lock (_u) return _u.LastOrDefault(); } } public static UndoItem Redo { get { lock (_u) return _r.LastOrDefault(); } } public static void Clear() { lock (_u) { _u.Clear(); _r.Clear(); } Changed?.Invoke(); }
        static void Push(UndoItem i) { lock (_u) { _u.Add(i); if (_u.Count > Keep) _u.RemoveAt(0); _r.Clear(); } Changed?.Invoke(); }
        static string Few(IList<string> l) => l.Count == 1 ? Path.GetFileName(l[0]) : I18n.F("{0}개 항목", l.Count);
        /// <summary>되돌릴 수 없는 일: 그 앞의 일을 말없이 되돌리지 않게 자리를 남김</summary>
        public static void Block(string title) => Push(new UndoItem { Title = title });

        /// <summary>끝난 작업을 되돌릴 수 있게 적음 (취소했거나 일부 실패해도 이미 한 만큼)</summary>
        public static void Watch(Job j)
        {
            if (j.Spec.Runner != null) return; j.Finished += x =>
            {
                var t = x.Trace; bool mv = x.Spec.Op == OpKind.Move; string what = I18n.T(mv ? "이동" : "복사") + " · "; if (!t.Any) { if (t.Lost > 0 || t.Full) Block(what + Few(x.Spec.Sources)); return; }
                long end = Now(); var made = mv ? new List<Top>() : t.Made.ToList(); var pairs = t.Moved.Concat(mv ? t.Made.Select(m => (m.From, m.To)) : new (string, string)[0]).ToList(); var all = made.Select(m => m.To).Concat(pairs.Select(p => p.Item2)).ToList(); var again = x.Spec.Clone(); again.Plan = null; again.Conflict = Conflict.Rename;
                Push(new UndoItem { Title = what + Few(all), Warn = t.Lost > 0 ? I18n.F("덮어쓴 파일 {0}개는 되돌릴 수 없습니다.", t.Lost) : null, Back = say => made.Count > 0 ? Away(made, end) : MoveAll(pairs.Select(p => (p.Item2, p.Item1)), say), Again = say => made.Count > 0 ? Redo_(again) : MoveAll(pairs, say) });
            };
        }
        static List<string> Redo_(JobSpec s) { var j = new Job(s.Clone()); Engine.Run(j); return j.Failed.Select(f => f.Src + ": " + f.Error).ToList(); }
        public static void Renamed(List<(string from, string to)> l) { if (l.Count > 0) Push(new UndoItem { Title = I18n.T("이름 바꾸기") + " · " + Few(l.Select(x => x.to).ToList()), Back = s => Names(l.Select(x => (x.to, x.from)).Reverse()), Again = s => Names(l) }); }
        public static void Made(string p) { long end = Now(); var t = new List<Top> { new Top { To = p, Dir = Nix.Stat(p) is { IsDir: true } } }; bool dir = t[0].Dir; Push(new UndoItem { Title = I18n.T("새로 만들기") + " · " + Path.GetFileName(p), Back = s => Away(t, end), Again = s => { if (Nix.Stat(p) != null) return new() { I18n.F("이미 있음: {0}", p) }; if (dir) Sys.Mkdir(p, 0x1FF); else Sys.close(Sys.Create(p)); if (!dir) Sys.TryChmod(p, 0x1B6 & ~Nix.Umask); end = Now(); return new(); } }); }
        public static void Trashed(List<(string from, string to)> l)
        {
            if (l.Count == 0) return; var cur = l.ToList(); Push(new UndoItem { Title = I18n.T("휴지통으로") + " · " + Few(l.Select(x => x.from).ToList()), Back = s => { var bad = new List<string>(); foreach (var (from, to) in cur) try { if (!Bin.Restore(to, from)) bad.Add(I18n.F("그 자리에 이미 있어 그대로 둠: {0}", from)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { bad.Add(from + ": " + I18n.T(Nix.Say(ex))); } return bad; }, Again = s => { var n = new List<(string, string)>(); var bad = Bin.Recycle(cur.Select(x => x.from).Where(f => Nix.Stat(f) != null), n); cur = n; return bad; } });
        }
        static long Now() => (DateTime.UtcNow - DateTime.UnixEpoch).Ticks * 100;

        /// <summary>한 번 되돌림. 못 한 까닭들을 돌려줌 (하나도 못 했으면 목록에 남겨 다시 할 수 있게)</summary>
        public static List<string> Undo(Action<string> say) => Do(_u, _r, true, say); public static List<string> Again(Action<string> say) => Do(_r, _u, false, say);
        static List<string> Do(List<UndoItem> from, List<UndoItem> to, bool back, Action<string> say)
        {
            if (Interlocked.Exchange(ref _busy, 1) != 0) return new() { I18n.T("되돌리는 중입니다.") }; try
            {
                UndoItem i; lock (_u) { i = from.LastOrDefault(); if (i == null) return new(); if (i.Dead) { from.Remove(i); return new() { I18n.F("되돌릴 수 없는 일입니다: {0}", i.Title) }; } }
                _did = 0; List<string> bad; try { bad = (back ? i.Back : i.Again)(say ?? (x => { })); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { bad = new() { I18n.T(Nix.Say(ex)) }; } lock (_u) if (bad.Count == 0 || _did > 0) { from.Remove(i); to.Add(i); } return bad;
            }
            finally { _busy = 0; Changed?.Invoke(); }
        }
        static long _did;

        /// <summary>만든 것 치우기: 만든 뒤 그대로인 것만 휴지통으로</summary>
        static List<string> Away(List<Top> l, long end)
        {
            var bad = new List<string>(); var go = new List<string>(); foreach (var t in l) { if (Nix.Stat(t.To) == null) continue; if (Touched(t, end)) bad.Add(I18n.F("만든 뒤에 바뀌어 그대로 둠: {0}", t.To)); else if (Bin.Cannot(t.To) is { } why) bad.Add(t.To + ": " + why); else go.Add(t.To); } var sent = new List<(string, string)>(); bad.AddRange(Bin.Recycle(go, sent)); _did += sent.Count; return bad;
        }
        /// <summary>상태가 바뀐 때(ctime)로 봄: 고친 때는 원본의 것을 옮겨 적었으므로 믿을 수 없음</summary>
        static bool Touched(Top t, long end)
        {
            long lim = end + 100_000_000; if (Nix.Stat(t.To) is not { } s) return false; if (!t.Dir) return s.IsDir || s.Cns > lim; if (!s.IsDir) return true; long f = 0, d = 0; var st = new Stack<string>(); st.Push(t.To); try { while (st.Count > 0) { string q = st.Pop(); foreach (var n in Sys.Names(q)) { var x = Nix.Stat(q + "/" + n); if (x is not { } y) return true; if (y.IsDir) { d++; st.Push(q + "/" + n); if (y.Cns > lim) return true; } else { f++; if (y.Cns > lim) return true; } } } } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; } return f != t.Files || d != t.Folders;
        }
        static List<string> Names(IEnumerable<(string from, string to)> l) { var bad = new List<string>(); foreach (var (a, b) in l) try { if (Nix.Stat(a) == null) bad.Add(I18n.F("찾을 수 없음: {0}", a)); else if (!Nix.RenameNew(a, b) && !(Engine.SameId(a, b) && Ren(a, b))) bad.Add(I18n.F("그 자리에 이미 있어 그대로 둠: {0}", b)); else _did++; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { bad.Add(a + ": " + I18n.T(Nix.Say(ex))); } return bad; }
        static bool Ren(string a, string b) { Nix.Rename(a, b); return true; }

        /// <summary>제자리로 옮김: 같은 자리에 무엇이 있으면 폴더는 합치고, 파일은 덮어쓰지 않고 알려 줌</summary>
        static List<string> MoveAll(IEnumerable<(string from, string to)> l, Action<string> say)
        {
            var bad = new List<string>(); foreach (var (a, b) in l.ToList()) try { One(a, b, bad, say); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { bad.Add(a + ": " + I18n.T(Nix.Say(ex))); } return bad;
        }
        static void One(string a, string b, List<string> bad, Action<string> say)
        {
            say?.Invoke(a); if (Nix.Stat(a) is not { } s) { if (Nix.Stat(b) == null) bad.Add(I18n.F("찾을 수 없음: {0}", a)); return; } if (Nix.Stat(b) is { } d)
            {
                if (s.IsDir && d.IsDir) { foreach (var n in Sys.Names(a)) One(a + "/" + n, b + "/" + n, bad, say); Sys.TryRmdir(a); return; } bad.Add(I18n.F("그 자리에 이미 있어 그대로 둠: {0}", b)); return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(b)); try { if (Nix.RenameNew(a, b)) { _did++; return; } bad.Add(I18n.F("그 자리에 이미 있어 그대로 둠: {0}", b)); return; } catch (IOException ex) when (Sys.Code(ex) == 18) { }
            string tmp = Path.Combine(Path.GetDirectoryName(b), "." + Guid.NewGuid().ToString("N").Substring(0, 8) + Engine.Tail); Sys.Mkdir(tmp, 0x1C0); var j = new Job(new JobSpec { Op = OpKind.Move, Sources = { a }, Dest = tmp, Conflict = Conflict.Skip }); Engine.Run(j); string got = Path.Combine(tmp, Path.GetFileName(a)); if (Nix.Stat(got) != null) { if (Nix.Stat(b) == null && Nix.RenameNew(got, b)) _did++; else One(got, b, bad, say); } foreach (var f in j.Failed) bad.Add(f.Src + ": " + f.Error); if (!Sys.TryRmdir(tmp)) bad.Add(I18n.F("옮기다 남은 것이 있습니다: {0}", tmp));
        }
    }
}

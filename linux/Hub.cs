// 색인을 돌보는 곳 (리눅스): 저장한 것을 읽고 → 폴더의 고친 때를 보고 밀린 것만 따라잡고 → 켜져 있는 동안은 커널이 알려 주는 대로(inotify).
// 관리자 권한이 필요 없고, 내가 볼 수 없는 폴더는 나오지 않음
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace MapNow.Find
{
    public enum HubState { Off, Reading, Ready }
    public sealed class Hub
    {
        static readonly object _il = new(); static Hub _i; public static bool On => _i != null; public static Hub Start() { lock (_il) { if (_i == null) { _i = new Hub(true); new Thread(_i.Begin) { IsBackground = true, Name = "index" }.Start(); } return _i; } }
        /// <summary>명령줄용: 저장한 것을 읽고 밀린 것만 따라잡아 돌려줌 (지켜보지 않음)</summary>
        public static Hub Once(Action<long> step = null) { var h = new Hub(false); h.Step = step; h.Begin(); return h; }
        public static string Dir => Path.Combine(Kit.StateDir, "index"); static string F => Path.Combine(Dir, "index.db");

        // ── 어디를 찾을지 ──
        /// <summary>all = 이 컴퓨터 전체 · home = 내 폴더와 연결한 디스크만</summary>
        public static string Where { get => Kit.Get("find.where", "all"); set => Kit.Set("find.where", value); }
        public static bool Network { get => Kit.GetBool("find.net", false); set => Kit.Set("find.net", value); }
        static List<string> Lines(string k) => Kit.Get(k).Split('\n').Select(x => x.Trim()).Where(x => x.StartsWith("/")).Select(Nix.NoSlash).Distinct().ToList();
        public static List<string> Extra { get => Lines("find.extra"); set => Kit.Set("find.extra", string.Join("\n", value)); } public static List<string> Without { get => Lines("find.without"); set => Kit.Set("find.without", string.Join("\n", value)); }

        public readonly Index X; public HubState State { get; private set; } = HubState.Off; public long Seen { get; private set; } public DateTime Last { get; private set; } public event Action Changed, StateChanged; Action<long> Step; readonly bool _live; Watch _w; Vol V => X.Vols.Count > 0 ? X.Vols[0] : null; public int Watched => _w?.Count ?? 0; public bool Partly => _w == null || !_w.Ok || _w.Full; readonly SemaphoreSlim _one = new(1, 1); bool _dirty; public bool Loaded { get; private set; }
        Hub(bool live) { _live = live; var x = Load(); Loaded = x != null; X = x ?? new Index(); if (X.Vols.Count == 0) { var v = X.AddVol(""); v.Fs = "linux"; } }
        static Index Load() { try { var x = Index.Load(F); if (x != null && (x.Vols.Count != 1 || x.Vols[0].Path != "" || x.Vols[0].Guid != Shape())) { x.Dispose(); return null; } return x; } catch (Exception ex) { Kit.Log("색인을 읽지 못함: " + ex.Message); return null; } }
        /// <summary>찾을 곳이 바뀌면 다시 읽도록 색인에 함께 적어 둠</summary>
        static string Shape() => Where + "|" + Network + "|" + string.Join(";", Extra) + "|" + string.Join(";", Without);

        // ── 볼 곳 고르기 ──
        List<string> _roots; HashSet<string> _skip; string _map; static readonly string[] Never = { "/proc", "/sys", "/dev", "/run", "/snap", "/var/lib/docker", "/var/lib/containers", "/var/lib/snapd", "/var/lib/flatpak/repo", "/var/lib/lxcfs", "/lost+found", "/var/run", "/ostree", "/sysroot" };
        void Map()
        {
            var all = Disks.All(); var skip = new HashSet<string>(Never); foreach (var w in Without) skip.Add(w); var ex = Extra; var seen = new Dictionary<string, string>(); var roots = new List<string>(ex); foreach (var m in all.OrderBy(m => m.At.Length))
            {
                if (m.At == "/") { seen[m.Dev + m.Root] = "/"; continue; } bool bad = m.Pseudo || m.Fs is "ramfs" || m.Fs is "erofs" or "overlay" || m.Fs == "tmpfs" && m.At != "/tmp" || m.Network && !Network || !seen.TryAdd(m.Dev + m.Root, m.At); if (bad && !ex.Contains(m.At)) skip.Add(m.At); else if (!bad && m.Fs != "tmpfs" && !skip.Any(s => m.At.StartsWith(s + "/")) || m.At.StartsWith("/run/media/") && !bad) roots.Add(m.At);
            }
            if (Where == "home") roots.Add(Disks.Real_(Kit.Home)); else roots.Add("/"); foreach (var r in roots.Where(r => r.StartsWith("/run/")).ToList()) skip.Remove("/run"); _roots = roots.Distinct().ToList(); _skip = skip; _map = string.Join("\n", _roots) + "|" + string.Join("\n", skip.OrderBy(x => x));
        }
        static bool Under(string p, string top) => top == "/" || p == top || p.StartsWith(top + "/", StringComparison.Ordinal);
        /// <summary>폴더 하나의 목록 (볼 곳이 아니면 거기로 가는 길만). 열 수 없으면 null</summary>
        List<Index.Item> List(string dir)
        {
            HashSet<string> only = null; if (dir == "/run" || !_roots.Any(r => Under(dir, r))) { only = new(); string pre = dir == "/" ? "/" : dir + "/"; foreach (var r in _roots) if (r.StartsWith(pre) && r != dir) only.Add(r.Substring(pre.Length).Split('/')[0]); if (only.Count == 0) return new(); }
            List<string> n; try { n = Sys.Names(dir); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; } var l = new List<Index.Item>(n.Count); string p = dir == "/" ? "/" : dir + "/"; foreach (var x in n) if (only == null || only.Contains(x)) if (Item(p + x, x) is { } i) l.Add(i); return l;
        }
        static Index.Item Item(string path, string name) => Nix.Stat(path) is not { } s ? null : new Index.Item { Name = name, Dir = s.IsDir, Attr = (name[0] == '.' ? 2u : 0) | (s.IsLink ? 0x400u : 0) | ((s.Mode & 0x92) == 0 && !s.IsLink ? 1u : 0) | 0x80, Size = s.IsReg ? s.Size : 0, Written = Index.Ft(s.Mns), Created = Index.Ft(s.Bns) };
        /// <summary>찾지 않는 폴더: 정해 둔 곳과 휴지통 안</summary>
        bool Skip(string p) => _skip.Contains(p) || p.EndsWith("/Trash", StringComparison.Ordinal) && p == Bin_ || p.IndexOf("/.Trash", StringComparison.Ordinal) is >= 0 and var i && (i + 7 == p.Length || p[i + 7] == '-'); static string Bin_ => Path.Combine(Kit.DataHome, "Trash");

        // ── 읽기 ──
        void Begin()
        {
            Map(); if (_live) { _w = new Watch(); _w.Hit += Hit; _w.Idle += Settle; _w.Lost += () => { lock (_ev) _all = true; }; _w.Mounts += () => { lock (_ev) _mnt = true; }; }
            try { Directory.CreateDirectory(Dir); Kit.Private(Dir); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Kit.Log("색인 폴더: " + ex.Message); }
            if (!Loaded) { Full(); if (!_live) Save(); return; } if (_live) { State = HubState.Ready; X.Lock.EnterWriteLock(); try { if (X.Count > 0) X.MergePending(); } finally { X.Lock.ExitWriteLock(); } Raise(); } Quick(); Set(HubState.Ready); if (_live) { Guard(); if (DateTime.UtcNow.Ticks - V.Usn > TimeSpan.FromHours(6).Ticks) Sizes(); }
        }
        void Set(HubState s) { State = s; StateChanged?.Invoke(); } void Raise() { _dirty = true; Changed?.Invoke(); }
        /// <summary>처음부터 모두 읽음</summary>
        void Full()
        {
            Set(HubState.Reading); var sw = Stopwatch.StartNew(); var t0 = DateTime.UtcNow; _one.Wait(); try { V.Guid = Shape(); Walk(new List<(int, string)> { (V.Root, "/") }); X.Lock.EnterWriteLock(); try { X.BuildOrder(); X.DropTable(); V.Scanned = t0; V.Usn = t0.Ticks; } finally { X.Lock.ExitWriteLock(); } } finally { _one.Release(); } Last = DateTime.Now; Kit.Log($"색인: 항목 {X.Alive:N0} · {sw.Elapsed.TotalSeconds:0.0}초 · {X.Bytes >> 20} MB"); Set(HubState.Ready); Raise(); if (_live) { Guard(); Save(); }
        }
        /// <summary>이 폴더들과 그 안을 모두 (여러 스레드)</summary>
        void Walk(List<(int e, string p)> from)
        {
            var st = new Stack<(int e, string p)>(from); int busy = 0; var tell = Stopwatch.StartNew(); var ts = new Thread[Math.Clamp(Environment.ProcessorCount / 2, 1, 4)]; for (int i = 0; i < ts.Length; i++)
            {
                ts[i] = new Thread(() => { while (true) { (int e, string p) d; lock (st) { while (st.Count == 0) { if (busy == 0) { Monitor.PulseAll(st); return; } Monitor.Wait(st); } d = st.Pop(); busy++; } try { var l = List(d.p); if (l != null) { List<(int e, string name)> sub; X.Lock.EnterWriteLock(); try { if (X.IsDead(d.e)) continue; sub = X.Sync(V, d.e, l, Drop); Seen = X.Alive; } finally { X.Lock.ExitWriteLock(); } string b = d.p == "/" ? "/" : d.p + "/"; lock (st) { foreach (var (e, n) in sub) if (!Skip(b + n)) st.Push((e, b + n)); Monitor.PulseAll(st); } } } catch (Exception ex) { Kit.Log("색인 " + d.p + ": " + ex.Message); } finally { lock (st) { busy--; if (busy == 0) Monitor.PulseAll(st); if (tell.ElapsedMilliseconds > 250) { tell.Restart(); Step?.Invoke(Seen); ThreadPool.QueueUserWorkItem(_ => StateChanged?.Invoke()); } } } } }) { IsBackground = true, Name = "read" + i }; ts[i].Start();
            }
            foreach (var t in ts) t.Join();
        }
        void Drop(int e) => _w?.Drop(e);
        List<(int e, string p)> Dirs(Func<int, bool> f = null)
        {
            var r = new List<(int, string)>(); X.Lock.EnterReadLock(); try { X.At("/"); var st = new Stack<(int, string)>(); st.Push((V.Root, "/")); while (st.Count > 0) { var (e, p) = st.Pop(); if (f == null || f(e)) r.Add((e, p)); string b = p == "/" ? "/" : p + "/"; foreach (int k in X.Kids(e)) if (X.IsDir(k)) { string q = b + X.Name(k); if (!Skip(q)) st.Push((k, q)); } } } finally { X.Lock.ExitReadLock(); } return r;
        }
        /// <summary>밀린 것 따라잡기: 폴더의 고친 때만 보고, 바뀐 폴더의 목록만 다시 (지켜보는 폴더는 뺌)</summary>
        public void Quick(bool all = true)
        {
            _one.Wait(); try
            {
                var sw = Stopwatch.StartNew(); uint lim = Index.Sec(V.Scanned.ToFileTimeUtc()); lim = lim > 3 ? lim - 3 : 0; var now = DateTime.UtcNow; var l = Dirs(all ? null : e => _w == null || !_w.Has(e)); var bad = new System.Collections.Concurrent.ConcurrentBag<(int, string, uint)>();
                Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, Math.Max(1, l.Count)), new ParallelOptions { MaxDegreeOfParallelism = 4 }, r => { for (int i = r.Item1; i < r.Item2 && i < l.Count; i++) { var (e, p) = l[i]; if (Nix.Stat(p) is not { } s) { bad.Add((e, null, 0)); continue; } uint t = Index.Sec(Index.Ft(s.Mns)); if (t != X.Written(e) || t >= lim || p == "/") bad.Add((e, p, t)); } });
                var go = bad.Where(b => b.Item2 != null).Select(b => (b.Item1, b.Item2)).ToList(); int v0 = X.Version; if (go.Count > 0) { Walk(go); X.Lock.EnterWriteLock(); try { foreach (var (e, p, t) in bad) if (p != null && !X.IsDead(e)) X.SetTime(e, t); if (X.Count > 0) X.MergePending(); } finally { X.Lock.ExitWriteLock(); } } V.Scanned = now; _quick = DateTime.UtcNow; Last = DateTime.Now; if (sw.ElapsedMilliseconds > 500) Kit.Log($"따라잡기: 폴더 {l.Count:N0} · 바뀐 폴더 {go.Count:N0} · {sw.Elapsed.TotalSeconds:0.0}초"); if (X.Version != v0) Raise();
            }
            finally { _one.Release(); }
        }
        DateTime _quick; int _q;
        /// <summary>찾기 화면을 열 때: 지켜보지 못하는 곳이 있으면 뒤에서 한 번 따라잡음</summary>
        public void Fresh() { if (State != HubState.Ready || !Partly || DateTime.UtcNow - _quick < TimeSpan.FromSeconds(15) || Interlocked.Exchange(ref _q, 1) == 1) return; Task.Run(() => { try { Quick(false); Guard(); } finally { _q = 0; } }); }
        /// <summary>꺼져 있던 동안 안의 내용만 바뀐 파일의 크기 · 날짜 (천천히)</summary>
        void Sizes() { new Thread(() => { Nix.LowerThread(); foreach (var (e, p) in Dirs()) { var l = List(p); if (l == null) continue; X.Lock.EnterWriteLock(); try { if (!X.IsDead(e)) foreach (var (k, n) in X.Sync(V, e, l, Drop)) lock (_ev) _new.Add((k, (p == "/" ? "/" : p + "/") + n)); } finally { X.Lock.ExitWriteLock(); } } V.Usn = DateTime.UtcNow.Ticks; Settle(); Raise(); }) { IsBackground = true, Name = "sizes" }.Start(); }
        /// <summary>폴더마다 지켜보기를 걺: 내 폴더 먼저, 그다음 연결한 디스크, 시스템 폴더는 걸지 않음</summary>
        void Guard()
        {
            if (_w == null || !_w.Ok) return; string home = Disks.Real_(Kit.Home) + "/"; int n = 0; foreach (var (e, p) in Dirs().OrderBy(d => (d.p + "/").StartsWith(home) ? Hidden(d.p, home) ? 1 : 0 : 2)) { if (!(p + "/").StartsWith(home) && !_roots.Any(r => r != "/" && Under(p, r))) continue; if (Noisy(p, home)) continue; if (!_w.Add(e, p) && _w.Full) break; n++; } StateChanged?.Invoke();
        }
        static bool Hidden(string p, string home) => p.Length > home.Length && p[home.Length] == '.';
        /// <summary>쉬지 않고 바뀌는 곳(캐시)은 지켜보지 않고 따라잡기로</summary>
        static bool Noisy(string p, string home) => p.StartsWith(home + ".cache") || p.StartsWith(home + ".mozilla") || p.StartsWith(home + ".local/state") || p.StartsWith(home + ".config/google-chrome") || p.StartsWith(home + ".config/chromium") || p.StartsWith(home + ".var/app") && p.Contains("/cache");

        // ── 바뀐 것 반영 ──
        readonly object _ev = new(); readonly Dictionary<int, HashSet<string>> _hit = new(); readonly List<(int e, string p)> _new = new(); bool _all, _mnt; Stopwatch _since; DateTime _save = DateTime.UtcNow;
        void Hit(int e, string name) { bool go; lock (_ev) { if (!_hit.TryGetValue(e, out var s)) _hit[e] = s = new(); if (s.Count < 200) s.Add(name); _since ??= Stopwatch.StartNew(); go = _since.ElapsedMilliseconds > 1500; } if (go) Settle(); }
        void Settle()
        {
            if (State != HubState.Ready) return; List<KeyValuePair<int, HashSet<string>>> l; List<(int e, string p)> nw; bool all, mnt; lock (_ev) { l = _hit.ToList(); _hit.Clear(); nw = _new.ToList(); _new.Clear(); all = _all; mnt = _mnt; _all = _mnt = false; _since = null; }
            if (all || mnt) { string was = _map; Map(); if (_map != was || all) Task.Run(() => { Quick(); Guard(); }); } if (l.Count == 0 && nw.Count == 0) { Keep(); return; } if (!_one.Wait(0)) { lock (_ev) { foreach (var x in l) { if (!_hit.TryGetValue(x.Key, out var s)) _hit[x.Key] = x.Value; else s.UnionWith(x.Value); } _new.AddRange(nw); } return; }
            int v0 = X.Version; try
            {
                foreach (var (e, names) in l)
                {
                    string p; X.Lock.EnterReadLock(); try { if (X.IsDead(e)) continue; p = X.OnDisk(e); } finally { X.Lock.ExitReadLock(); } string b = p == "/" ? "/" : p + "/"; uint t = Nix.Stat(p) is { } me ? Index.Sec(Index.Ft(me.Mns)) : 0;
                    if (names.Count >= 200) { var k = List(p); if (k == null) continue; X.Lock.EnterWriteLock(); try { if (!X.IsDead(e)) foreach (var (d, n) in X.Sync(V, e, k, Drop)) nw.Add((d, b + n)); } finally { X.Lock.ExitWriteLock(); } }
                    else foreach (var n in names) { var i = Item(b + n, n); X.Lock.EnterWriteLock(); try { if (X.IsDead(e)) break; int d = X.One(V, e, n, i, Drop); if (d >= 0) nw.Add((d, b + n)); } finally { X.Lock.ExitWriteLock(); } }
                    X.Lock.EnterWriteLock(); try { if (t != 0 && !X.IsDead(e)) X.SetTime(e, t); } finally { X.Lock.ExitWriteLock(); }
                }
                nw.RemoveAll(x => Skip(x.p)); if (nw.Count > 0) { var top = nw.ToList(); foreach (var (e, p) in top) _w?.Add(e, p); int from = X.Count; Walk(top); if (_w != null && !_w.Full) { var more = new List<(int, string)>(); X.Lock.EnterReadLock(); try { var st = new Stack<(int, string)>(top.Where(t => !X.IsDead(t.e))); while (st.Count > 0) { var (e, p) = st.Pop(); foreach (int k in X.Kids(e)) if (X.IsDir(k)) { more.Add((k, p + "/" + X.Name(k))); st.Push((k, p + "/" + X.Name(k))); } } } finally { X.Lock.ExitReadLock(); } foreach (var (e, p) in more) if (!Skip(p)) _w.Add(e, p); if (more.Count > 0) Walk(top.Concat(more).ToList()); } }   // 지켜보기를 거는 사이에 생긴 것까지
                X.Lock.EnterWriteLock(); try { if (X.Dirty) X.MergePending(); if (X.DeadCount > 200_000 && X.DeadCount > X.Alive / 2) { X.Compact(); _w?.Clear(); all = true; } } finally { X.Lock.ExitWriteLock(); } if (all && _w != null) Task.Run(Guard);
            }
            finally { _one.Release(); } if (X.Version != v0) Raise(); Keep();
        }
        void Keep() { if (_dirty && DateTime.UtcNow - _save > TimeSpan.FromMinutes(10)) Save(); }
        public void Save()
        {
            if (V == null || State != HubState.Ready) return; _save = DateTime.UtcNow; _dirty = false; try { X.Lock.EnterReadLock(); try { X.Save(F); } finally { X.Lock.ExitReadLock(); } if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(F, (UnixFileMode)0x180); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Kit.Log("색인을 저장하지 못함: " + ex.Message); }
        }
        /// <summary>처음부터 다시 (찾을 곳을 바꿨을 때)</summary>
        public static Hub Restart() { lock (_il) { var o = _i; _i = null; o?._w?.Dispose(); try { File.Delete(F); } catch (IOException) { } } return Start(); }
        public static void Close() { Hub h; lock (_il) h = _i; h?.Save(); }

        // ── 찾기 ──
        public Result Find(string text, QOpt o, string filter, string sort, bool desc, CancellationToken ct, Action<Result> partial = null) { RunLog.Load(); var q = Query.Parse(text, o, filter); var r = Search.Run(X, q, sort, desc, true, ct, RunLog.I, partial); int root = V.Root; if (Array.IndexOf(r.Ids, root) >= 0) r.Ids = r.Ids.Where(e => e != root).ToArray(); return r; }
    }
}

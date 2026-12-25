// 색인을 돌보는 곳: 켜기(저장한 것 읽기 → 밀린 것 따라잡기) · 드라이브마다 읽는 방법 고르기 · 바뀐 것 반영 · 저장. 찾기 화면 · 단축키 막대 · 명령 줄이 함께 씀
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NowKit;

namespace MapNow.Find
{
    public enum VolState { Wait, Reading, Ready, Off, Error }
    public sealed class DriveInfoRow { public string Path = "", Fs = "", Label = "", Guid = "", Note = "", How = ""; public uint Serial; public long Items; public bool Removable, Network, On; public VolState State; public double Progress = -1; }

    public sealed class Hub
    {
        public static Hub I { get { lock (_il) return _i; } } static Hub _i; static readonly object _il = new object();
        /// <summary>처음 쓸 때 켬 (찾기를 안 쓰면 색인도 메모리도 없음)</summary>
        public static Hub Start() { lock (_il) { if (_i == null) { _i = new Hub(Folder()); _i.Begin(); } return _i; } }
        public static bool On => _i != null; static string _dir;
        /// <summary>색인을 둘 곳: 나만 읽을 수 있는 폴더 (포터블이면 앱 옆이 먼저, 권한을 정할 수 없으면 내 폴더로)</summary>
        public static string Folder() { lock (_il) return _dir ?? (_dir = Choose(Kit.Portable ? Path.Combine(Kit.DataDir, "index") : null, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NAMU.LABS", Kit.Meta.Name, "index"))); }
        internal static string Choose(string near, string mine)
        {
            if (near != null) { if (Private.Make(near)) return near; foreach (var f in new[] { "index.db", "index.db.tmp" }) try { File.Delete(Path.Combine(near, f)); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } } if (!Private.Make(mine)) Kit.Log("색인 폴더의 권한을 정하지 못했습니다."); return mine;
        }

        public Index X = new Index(); public string Dir_; string F => Path.Combine(Dir_, "index.db"); public event Action Changed, StateChanged; public bool Loaded { get; private set; }
        readonly Dictionary<string, DriveInfoRow> _rows = new Dictionary<string, DriveInfoRow>(StringComparer.OrdinalIgnoreCase); readonly CancellationTokenSource _stop = new CancellationTokenSource(); readonly AutoResetEvent _wake = new AutoResetEvent(false); Thread _t; volatile bool _seen; volatile bool _poke; int _saved; DateTime _savedAt = DateTime.UtcNow, _driveAt; readonly HashSet<string> _redo = new HashSet<string>(StringComparer.OrdinalIgnoreCase); readonly Dictionary<byte, Watch> _watch = new Dictionary<byte, Watch>(); bool _svc; public string LastError;
        public Hub(string dir) { Dir_ = dir; }

        // ── 설정 ──
        /// <summary>드라이브마다 켜고 끔 (정하지 않았으면: PC 안의 드라이브 켬 · 이동식 · 네트워크 끔)</summary>
        public static Dictionary<string, bool> Choice { get { var r = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); foreach (var l in Kit.Get("find.drives", "").Split('\n')) { int i = l.LastIndexOf('='); if (i > 0) r[l.Substring(0, i)] = l[l.Length - 1] == '1'; } return r; } set => Kit.Set("find.drives", string.Join("\n", value.Select(x => x.Key + "=" + (x.Value ? "1" : "0")))); }
        public static List<string> Extra { get => Kit.Get("find.folders", "").Split('\n').Where(x => x.Length > 0).ToList(); set => Kit.Set("find.folders", string.Join("\n", value)); }
        public static void LoadExclude() { Search.Ex = new Exclude { Folders = Kit.Get("find.ex.folders", "").Split('\n').Where(x => x.Length > 0).ToList(), Files = Kit.Get("find.ex.files", ""), Only = Kit.Get("find.only", ""), Hidden = Kit.GetBool("find.ex.hidden", false), System = Kit.GetBool("find.ex.system", false) }; }
        public static void SaveExclude(Exclude e) { Kit.Set("find.ex.folders", string.Join("\n", e.Folders)); Kit.Set("find.ex.files", e.Files); Kit.Set("find.only", e.Only); Kit.Set("find.ex.hidden", e.Hidden); Kit.Set("find.ex.system", e.System); LoadExclude(); I?.Changed?.Invoke(); }
        static string KeyOf(DriveInfoRow r) => r.Guid.Length > 0 ? r.Guid : r.Path;
        public void SetDrive(DriveInfoRow r, bool on) { var c = Choice; c[KeyOf(r)] = on; Choice = c; _driveAt = default(DateTime); Wake(); }
        public List<DriveInfoRow> Rows() { lock (_rows) return _rows.Values.OrderBy(r => r.Network).ThenBy(r => r.Path).ToList(); }
        /// <summary>한 줄 요약 (읽는 중이면 그것부터)</summary>
        public string Status { get { var l = Rows(); var r = l.FirstOrDefault(x => x.State == VolState.Reading); if (r != null) return I18n.F("{0} 읽는 중… {1}개", r.Path, r.Items.ToString("N0")) + (r.Progress >= 0 ? " · " + (r.Progress * 100).ToString("0") + "%" : ""); if (!Loaded) return I18n.T("색인을 여는 중…"); return ""; } }
        bool _listed; public bool Busy => !Loaded || !_listed || Rows().Any(r => r.State == VolState.Reading || r.State == VolState.Wait);

        void Begin() { LoadExclude(); _t = new Thread(Loop) { IsBackground = true, Name = "index" }; _t.Start(); }
        public void Stop() { _stop.Cancel(); _wake.Set(); if (_t != null && !_t.Join(8000)) return; lock (_watch) foreach (var w in _watch.Values) w.Dispose(); try { if (Loaded && X.Version != _saved) Save(); } catch (Exception ex) { Kit.Log("색인 저장 실패: " + ex.Message); } lock (_il) if (_i == this) _i = null; }
        /// <summary>화면에 보이는 동안은 자주(0.5초), 숨어 있으면 뜸하게</summary>
        public void Seen(bool on) { _seen = on; if (on) Wake(); }
        public void Wake() { _poke = true; _wake.Set(); }
        public void Rescan(string path = null) { lock (_redo) foreach (var r in Rows()) if (path == null || string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase)) { _redo.Add(r.Path); _bad.Remove(KeyOf(r)); } Wake(); }
        /// <summary>이름표를 통째로 읽지 못한 드라이브: 실패한 수. 한도를 넘었거나 읽을 수 없으면 다시 묻지 않고(사용자가 '다시 읽기' 를 누를 때까지) 폴더를 훑음</summary>
        readonly Dictionary<string, int> _bad = new Dictionary<string, int>(); const int Never = 100; bool Bad(DriveInfoRow r) { lock (_redo) return _bad.TryGetValue(KeyOf(r), out int n) && n >= 3; }

        void Loop()
        {
            try { var sw = Stopwatch.StartNew(); var x = Index.Load(F); if (x != null) { X = x;   /* 옛 것은 치우지 않고 둠: 아직 읽고 있는 화면이 있을 수 있음 (다 쓰면 저절로 치워짐) */ foreach (var v in x.Vols) { v.Online = false; } LoadMs = sw.ElapsedMilliseconds; } Loaded = true; _saved = X.Version; } catch (Exception ex) { Kit.Log("색인 열기 실패: " + ex); Loaded = true; }
            if (App.Test.Length > 0 && Environment.GetEnvironmentVariable("SWIFT_TEST_FROZEN") != null) { foreach (var v in X.Vols) v.Online = true; _listed = true; Tell(true); return; }   /* 재 보기용: 저장한 색인만 */
            Tell(true); while (!_stop.IsCancellationRequested)
            {
                try { Tick(); } catch (OperationCanceledException) { break; } catch (Exception ex) { LastError = ex.Message; Kit.Log("색인: " + ex.GetType().Name + " " + ex.Message); }
                _wake.WaitOne(_seen ? 500 : 15000);
            }
        }
        public long LoadMs; void Tell(bool state) { if (state) StateChanged?.Invoke(); Changed?.Invoke(); }

        void Tick()
        {
            bool poke = _poke; _poke = false; if (poke || DateTime.UtcNow - _driveAt > TimeSpan.FromSeconds(_seen ? 3 : 30)) Drives(); int v0 = X.Version;
            foreach (var r in Rows().Where(r => r.On)) { _stop.Token.ThrowIfCancellationRequested(); bool redo; lock (_redo) redo = _redo.Remove(r.Path); var v = Of(r); try { if (redo || v == null || r.State == VolState.Wait) Open(r, v, redo); else if (r.State == VolState.Ready) Follow(r, v); } catch (OperationCanceledException) { throw; } catch (Exception ex) { r.State = VolState.Error; r.Note = ex.Message; LastError = ex.Message; Kit.Log("색인 " + r.Fs + ": " + ex.GetType().Name); StateChanged?.Invoke(); } }
            if (X.Version != v0) Tell(false);
            if (X.DeadCount > 200000 && X.DeadCount > X.Count / 4) { Write(() => X.Compact()); Tell(false); }
            if (X.Version != _saved && DateTime.UtcNow - _savedAt > TimeSpan.FromMinutes(120)) Save();   /* 색인을 자주 쓰지 않음: 꺼질 때 저장하고, 못 했으면 저널로 따라잡음 */ if (!_seen && X.HasTable) Write(() => X.DropTable());
        }
        void Write(Action a) { X.Lock.EnterWriteLock(); try { a(); } finally { X.Lock.ExitWriteLock(); } }
        public void Save() { X.Lock.EnterReadLock(); try { int v = X.Version; bool dirty = X.Dirty; if (dirty) { X.Lock.ExitReadLock(); Write(() => X.MergePending()); X.Lock.EnterReadLock(); } X.Save(F); _saved = v; _savedAt = DateTime.UtcNow; } finally { X.Lock.ExitReadLock(); } }
        Vol Of(DriveInfoRow r) => X.Vols.FirstOrDefault(v => r.Guid.Length > 0 ? v.Guid == r.Guid && v.Serial == r.Serial : string.Equals(v.Path, r.Path, StringComparison.OrdinalIgnoreCase));

        // ── 드라이브 목록 ──
        /// <summary>(시험용) 이 폴더들만 드라이브처럼</summary>
        public static Func<List<DriveInfoRow>> TestDrives;
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool GetVolumeNameForVolumeMountPointW(string mp, StringBuilder n, int l);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool GetVolumeInformationW(string r, StringBuilder n, int nl, out uint serial, out uint a, out uint b, StringBuilder fs, int fl);
        static List<DriveInfoRow> Now()
        {
            if (TestDrives != null) return TestDrives(); if (App.Test.Length > 0) return (Environment.GetEnvironmentVariable("SWIFT_TEST_DRIVES") ?? "").Split(';').Where(p => p.Length > 0).Select(p => new DriveInfoRow { Path = p.TrimEnd('\\') }).ToList();   /* 시험에서는 진짜 드라이브를 절대 읽지 않음 */ var r = new List<DriveInfoRow>(); foreach (var d in DriveInfo.GetDrives())
            {
                var x = new DriveInfoRow { Path = d.Name.Substring(0, 2).ToUpperInvariant(), Removable = d.DriveType == DriveType.Removable, Network = d.DriveType == DriveType.Network }; if (d.DriveType != DriveType.Fixed && !x.Removable && !x.Network) continue;
                if (!x.Network) { var n = new StringBuilder(261); var g = new StringBuilder(261); var fs = new StringBuilder(64); if (!GetVolumeInformationW(d.Name, n, 261, out x.Serial, out _, out _, fs, 64)) continue; GetVolumeNameForVolumeMountPointW(d.Name, g, 261); x.Guid = g.ToString(); x.Label = n.ToString(); x.Fs = fs.ToString(); } r.Add(x);
            }
            foreach (var p in Extra) if (Native.IsDir(p)) r.Add(new DriveInfoRow { Path = p.TrimEnd('\\'), Network = p.StartsWith(@"\\"), Fs = "" }); return r;
        }
        void Drives()
        {
            _driveAt = DateTime.UtcNow; var now = Now(); var ch = Choice; bool diff = false; foreach (var r in now) r.On = ch.TryGetValue(KeyOf(r), out var on) ? on : TestDrives != null || App.Test.Length > 0 || Extra.Any(p => string.Equals(p.TrimEnd('\\'), r.Path, StringComparison.OrdinalIgnoreCase)) || !r.Removable && !r.Network;
            lock (_rows)
            {
                foreach (var k in _rows.Keys.ToList()) if (!now.Any(n => n.Path == k && n.Guid == _rows[k].Guid && n.Serial == _rows[k].Serial)) { _rows.Remove(k); diff = true; }
                foreach (var n in now) { if (_rows.TryGetValue(n.Path, out var o)) { if (o.On != n.On) { o.On = n.On; o.State = n.On ? VolState.Wait : VolState.Off; diff = true; } o.Label = n.Label; continue; } n.State = n.On ? VolState.Wait : VolState.Off; _rows[n.Path] = n; diff = true; }
            }
            foreach (var v in X.Vols.ToList()) { var r = now.FirstOrDefault(n => n.Guid.Length > 0 ? n.Guid == v.Guid && n.Serial == v.Serial : string.Equals(n.Path, v.Path, StringComparison.OrdinalIgnoreCase)); bool on = r != null && r.On; if (r != null && !r.On || r == null && v.Guid.Length > 0 && now.Any(n => n.Path == v.Path && n.Guid == v.Guid && n.Serial != v.Serial)) { Unwatch(v); Write(() => X.RemoveVol(v)); diff = true; continue; } if (v.Online != on) { v.Online = on; if (!on) Unwatch(v); diff = true; } if (r != null && r.Path != v.Path) { Write(() => X.Rename(v, r.Path)); diff = true; } }
            _listed = true; if (diff) Tell(true);
        }

        // ── 드라이브 하나 열기: 따라잡기 → 안 되면 다시 읽기 ──
        static bool Admin = Kit.IsAdmin && App.Test.Length == 0; DateTime _svcAt;
        bool Service() { if (DateTime.UtcNow - _svcAt < TimeSpan.FromSeconds(60)) return _svc; _svcAt = DateTime.UtcNow; try { _svcRows = SvcClient.Status().state == 4 ? SvcClient.Hello() : null; _svc = _svcRows != null; } catch (Exception) { _svc = false; _svcRows = null; } return _svc; }
        List<DriveRow> _svcRows; /// <summary>서비스가 아는 그 드라이브가 내가 보는 것과 같은지 (글자만 같고 다른 디스크일 수 있음: subst · 사용자마다 다른 글자)</summary>
        bool Service(DriveInfoRow r) { if (Bad(r) || !Service()) return false; if (!Same(r) && DateTime.UtcNow - _svcAt > TimeSpan.FromSeconds(10)) { _svcAt = default(DateTime); if (!Service()) return false; } return Same(r); } bool Same(DriveInfoRow r) => _svcRows != null && _svcRows.Any(d => d.Letter == r.Path && d.Guid == r.Guid && d.Serial == r.Serial);
        public void ServiceChanged() { _svcAt = default(DateTime); Rescan(); }
        public bool ByService => _svc;
        void Set(DriveInfoRow r, VolState s, string note = "") { r.State = s; r.Note = note; StateChanged?.Invoke(); }
        void Open(DriveInfoRow r, Vol v, bool redo)
        {
            bool ntfs = r.Fs == "NTFS"; string how = ntfs && Admin && !Bad(r) ? "raw" : ntfs && Service(r) ? "service" : "scan"; if (v != null && v.How.Length > 0 && v.How != how && how != "scan") redo = true;   // 권한이 생겼으면 처음부터 (안 보이던 폴더까지)
            if (v != null && !redo)
            {
                v.Online = true; try { if (v.ById && v.Journal != 0) { Changes(r, v, how); _note = ""; Done(r, v, how); return; } } catch (JournalGone) { }
                if (!v.ById && r.Removable) { _note = ""; Done(r, v, how); }
            }
            _part = false; _note = ""; Set(r, VolState.Reading); bool fresh = v == null; if (fresh) Write(() => { v = X.AddVol(r.Path); v.Guid = r.Guid; v.Serial = r.Serial; v.Fs = r.Fs; v.Label = r.Label; }); v.Online = true;
            var seen = fresh ? null : Bits.New(X.Count); int upTo = X.Count; var sw = Stopwatch.StartNew(); if (how != "scan") try { Full(r, v, how, seen); } catch (Exception ex) when (ex is IOException || ex is System.ComponentModel.Win32Exception || ex is InvalidDataException || ex is TooMuch || ex is OutOfMemoryException || ex is OperationCanceledException && !_stop.IsCancellationRequested)
                {
                    // 반쯤 들어온 것은 버리고, 내 권한으로 폴더를 훑음
                    lock (_redo) { _bad.TryGetValue(KeyOf(r), out int k); _bad[KeyOf(r)] = ex is InvalidDataException || ex is TooMuch || ex is OutOfMemoryException ? Never : k + 1; } Kit.Log("이름표 읽기 실패 (" + how + "): " + ex.GetType().Name); _svcAt = default(DateTime); how = "scan"; Write(() => X.RemoveVol(v)); fresh = true; seen = null; Write(() => { v = X.AddVol(r.Path); v.Guid = r.Guid; v.Serial = r.Serial; v.Fs = r.Fs; v.Label = r.Label; }); v.Online = true; r.Progress = -1; Walk(r, v, null); _note = NoTable;
                } else { Walk(r, v, seen); if (Bad(r)) _note = NoTable; }
            Write(() => { X.KillOrphans(v); X.Fresh.Clear(); if (seen != null && !_part) X.Sweep(v, seen, upTo); if (fresh) X.BuildOrder(); else X.MergePending(); X.DropTable(); }); v.Scanned = DateTime.UtcNow; v.How = how; r.Note = ""; ScanMs = sw.ElapsedMilliseconds; Done(r, v, how); Tell(true); Save();
        }
        public long ScanMs; bool _part; string _note = ""; const string NoTable = "파일 이름표를 읽을 수 없어 폴더를 훑음", Holes = "읽지 못한 곳이 있음 — 디스크 검사를 해 보세요"; void Done(DriveInfoRow r, Vol v, string how) { r.How = how; r.Items = Items(v); Set(r, VolState.Ready, _note); if (!v.ById && !_watch.ContainsKey(v.Id)) lock (_watch) _watch[v.Id] = new Watch(r, Wake); }
        void Unwatch(Vol v) { lock (_watch) if (_watch.TryGetValue(v.Id, out var w)) { w.Dispose(); _watch.Remove(v.Id); } }
        unsafe long Items(Vol v) { long n = 0; byte* p = X._vol.P; for (int e = 0; e < X.Count; e++) if (p[e] == v.Id) n++; return n - 1; }
        void Apply(Vol v, List<FileRec> l, ulong[] seen) { if (l.Count == 0) return; Write(() => { foreach (var f in l) X.Upsert(v, f, seen); }); }

        /// <summary>관리자 권한(서비스 · 앱)으로 이름표를 통째로</summary>
        void Full(DriveInfoRow r, Vol v, string how, ulong[] seen)
        {
            v.ById = true; long all = 0, got = 0; var tell = Stopwatch.StartNew(); void Got(List<FileRec> l) { Apply(v, l, seen); got += l.Count; r.Items = got; r.Progress = all > 0 ? Math.Min(1, (double)got / all) : -1; if (tell.ElapsedMilliseconds > 400) { tell.Restart(); Tell(true); } }
            long skipped = 0; if (how == "service") skipped = SvcClient.All(r.Path[0], (j, u, n) => { v.Journal = j; v.Usn = u; all = n; }, Got, _stop.Token);
            else using (var d = OpenRaw(r.Path[0])) { var buf = new List<FileRec>(); skipped = Answerer.All(d, f => { buf.Add(f); if (buf.Count >= 4000) { Got(buf); buf = new List<FileRec>(); } }, (j, u, n) => { v.Journal = j; v.Usn = u; all = n; }, _stop.Token); Got(buf); }
            r.Progress = -1; if (skipped > 0) { _part = true; _note = Holes; }   // 읽지 못한 곳이 있으면 '안 보였으니 지워졌다' 고 하지 않음
        }
        /// <summary>(시험용) 이미지로</summary>
        public static Func<char, IRawVol> OpenRaw = c => new RawVol(c);

        /// <summary>폴더 훑기 (권한 없음 · NTFS 가 아닌 드라이브)</summary>
        void Walk(DriveInfoRow r, Vol v, ulong[] seen)
        {
            ulong j = 0; long u = 0; bool ids = r.Fs == "NTFS" && r.Path.Length == 2; if (ids) try { using (var s = new Usn(r.Path, false)) if (s.Query()) { j = s.Id; u = s.Next; } } catch (System.ComponentModel.Win32Exception) { } ids = j != 0; v.ById = ids; v.Journal = j; v.Usn = u; _part = false;
            var kind = r.Network ? Native.Kind.Network : r.Path.Length >= 2 && r.Path[1] == ':' ? Native.Volume(r.Path + "\\").Kind : Native.Kind.Unknown; int th = kind == Native.Kind.Ssd ? 6 : kind == Native.Kind.Network ? 4 : kind == Native.Kind.Unknown ? 4 : 2; long got = 0; var tell = Stopwatch.StartNew();
            void Count(int n) { got += n; r.Items = got; if (tell.ElapsedMilliseconds > 400) { tell.Restart(); Tell(true); } }
            if (ids) { Scan.Tree(r.Path, true, th, (p, rec, l) => { Write(() => { foreach (var i in l) { var f = new FileRec { Rec = i.Rec, Dir = i.Dir, Attr = i.Attr, Size = i.Size, Created = i.Created, Written = i.Written }; f.Names.Add((rec, i.Name)); X.Upsert(v, f, seen, true); } Count(l.Count); }); }, _stop.Token); return; }
            // 번호가 없는 곳: 폴더마다 맞춤. 지켜보기를 먼저 켜고 훑음: 훑는 동안 생긴 파일을 놓치지 않게 (다 훑은 뒤 바뀐 폴더로 다시 봄)
            lock (_watch) if (!_watch.ContainsKey(v.Id)) _watch[v.Id] = new Watch(r, Wake);
            var at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [r.Path] = v.Root }; ILookup<int, int> kids = null; X.Lock.EnterReadLock(); try { kids = seen == null ? new int[0].ToLookup(x => x) : Kids(v); } finally { X.Lock.ExitReadLock(); }
            Scan.Tree(r.Path, false, th, (p, rec, l) => { Write(() => { if (!at.TryGetValue(p, out int e)) return; at.Remove(p); foreach (var a in X.SyncDir(v, e, l, kids)) at[p + "\\" + a.name] = a.e; foreach (var i in kids[e]) if (!X.IsDead(i) && X.IsDir(i)) at[p + "\\" + X.Name(i)] = i; Count(l.Count); }); }, _stop.Token); _part = true;   // SyncDir 이 이미 맞춤
            Write(() => { });
        }
        ILookup<int, int> Kids(Vol v) { var l = new List<KeyValuePair<int, int>>(); for (int e = 0; e < X.Count; e++) if (!X.IsDead(e) && X.VolOf(e) == v && X.Parent(e) >= 0) l.Add(new KeyValuePair<int, int>(X.Parent(e), e)); return l.ToLookup(x => x.Key, x => x.Value); }

        void Follow(DriveInfoRow r, Vol v)
        {
            if (r.Fs == "NTFS" && r.How == "scan" && Service(r)) { if (v.How == "service") { r.How = "service"; StateChanged?.Invoke(); } else { Open(r, v, true); return; } }   // 부팅 뒤 서비스가 늦게 켜짐 · 방금 설치함
            if (v.ById) { try { Changes(r, v, r.How); } catch (JournalGone) { Open(r, v, true); } catch (IOException) when (r.How == "service") { _svcAt = default(DateTime); if (!Service(r)) { r.How = "scan"; StateChanged?.Invoke(); } } catch (Exception ex) when (r.How != "scan" && (ex is InvalidDataException || ex is TooMuch)) { lock (_redo) _bad[KeyOf(r)] = Never; Open(r, v, true); } return; }
            Watch w; lock (_watch) _watch.TryGetValue(v.Id, out w); if (w == null) return; var (dirs, all) = w.Take(); if (all) { Open(r, v, true); return; } if (dirs.Count == 0) return; if (dirs.Count > 3000) { Open(r, v, true); return; } Sync(r, v, dirs);
        }
        /// <summary>정말 없어졌는지 (권한이 없어 못 여는 것과 가림)</summary>
        static bool Gone(string p) { if (Native.GetFileAttributesW(Native.L(p)) != Native.INVALID_ATTR) return false; int e = System.Runtime.InteropServices.Marshal.GetLastWin32Error(); return e == Native.ERROR_FILE_NOT_FOUND || e == Native.ERROR_PATH_NOT_FOUND; }
        /// <summary>바뀌었다고 들은 폴더들만 다시 읽음 (새 폴더는 안까지)</summary>
        void Sync(DriveInfoRow r, Vol v, IEnumerable<string> dirs)
        {
            var lists = dirs.Select(d => (d, l: Scan.Dir(d, v.ById))).ToList(); var more = new List<(int e, string p)>(); Write(() => { var at = X.Resolve(lists.Select(x => x.d)); foreach (var (d, l) in lists) { if (!at.TryGetValue(d, out int e)) continue; if (l == null) { if (Gone(d) && e != v.Root) X.KillTree(e); continue; } foreach (var a in X.SyncDir(v, e, l)) more.Add((a.e, d.TrimEnd('\\') + "\\" + a.name)); } });
            while (more.Count > 0) { var now = more; more = new List<(int, string)>(); foreach (var (e, p) in now) { _stop.Token.ThrowIfCancellationRequested(); var l = Scan.Dir(p, v.ById); if (l != null) Write(() => { if (!X.IsDead(e)) foreach (var a in X.SyncDir(v, e, l, new int[0].ToLookup(x => x))) more.Add((a.e, p + "\\" + a.name)); }); } }
            r.Items = Items(v);
        }
        void Changes(DriveInfoRow r, Vol v, string how)
        {
            long u = v.Usn; List<FileRec> l; var dirty = new HashSet<uint>(); if (how == "service") l = SvcClient.Since(r.Path[0], v.Journal, ref u, _stop.Token); else if (how == "raw") using (var d = OpenRaw(r.Path[0])) l = Answerer.Since(d, v.Journal, ref u, _stop.Token);
            else
                using (var s = new Usn(r.Path, false))
                {
                    if (!s.Query() || s.Id != v.Journal || u < s.First) throw new JournalGone(); var ev = s.Read(ref u, v.Journal); var last = new Dictionary<uint, UsnEv>(); foreach (var e in ev) if (e.Rec >= 24) last[e.Rec] = e; l = new List<FileRec>();
                    foreach (var e in last.Values) { _stop.Token.ThrowIfCancellationRequested(); if (e.Deleted) { l.Add(new FileRec { Rec = e.Rec, Gone = true }); continue; } var f = Scan.ById(s.H, e); if (f != null) l.Add(f); else dirty.Add(e.ParentRec); }
                }
            if (l.Count > 0) { for (int k = 0; k < l.Count; k += 4000) { int k0 = k; Write(() => { for (int i = k0; i < Math.Min(l.Count, k0 + 4000); i++) X.Upsert(v, l[i]); }); } Write(() => X.Settle()); r.Items = Items(v); }
            if (dirty.Count > 0 && dirty.Count < 3000) { var ps = new List<string>(); X.Lock.EnterReadLock(); try { foreach (var d in dirty) { int e = X.EntryOfRec(v, d); if (e >= 0 && !X.IsDead(e)) ps.Add(X.FullPath(e)); } } finally { X.Lock.ExitReadLock(); } if (ps.Count > 0) Sync(r, v, ps); } v.Usn = u;
        }

        /// <summary>바뀐 폴더를 모아 두는 감시 (NTFS 저널이 없는 곳)</summary>
        sealed class Watch : IDisposable
        {
            FileSystemWatcher _w; readonly HashSet<string> _d = new HashSet<string>(StringComparer.OrdinalIgnoreCase); bool _all; readonly string _root; readonly Action _wake;
            public Watch(DriveInfoRow r, Action wake)
            {
                _root = r.Path; _wake = wake; if (r.Removable) return;   // 꽂아 쓰는 것은 지켜보지 않음: 지켜보는 동안에는 안전하게 꺼낼 수 없음
                try { _w = new FileSystemWatcher(_root + "\\") { IncludeSubdirectories = true, InternalBufferSize = 65536, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.Attributes }; FileSystemEventHandler h = (s, e) => Add(e.FullPath, e.ChangeType == WatcherChangeTypes.Changed); _w.Created += h; _w.Deleted += h; _w.Changed += h; _w.Renamed += (s, e) => { Add(e.FullPath, false); Add(e.OldFullPath, false); }; _w.Error += (s, e) => { lock (_d) _all = true; }; _w.EnableRaisingEvents = true; } catch { _w?.Dispose(); _w = null; }
            }
            void Add(string p, bool changed) { int i = p.LastIndexOf('\\'); if (i <= 0) return; lock (_d) if (_d.Count < 5000) _d.Add(i < _root.Length ? _root : p.Substring(0, i)); }
            public (List<string>, bool) Take() { lock (_d) { var r = (_d.ToList(), _all); _d.Clear(); _all = false; return r; } } public void Dispose() { _w?.Dispose(); _w = null; }
        }
        /// <summary>SwiftHaul 이 스스로 바꾼 곳은 바로 (지켜보지 않는 드라이브에서도)</summary>
        public void Touched(IEnumerable<string> dirs) { var l = dirs.Where(d => Vfs.KindOf(d) == Place.Local).ToList(); if (l.Count == 0) return; ThreadPool.QueueUserWorkItem(_ => { try { foreach (var r in Rows().Where(x => x.State == VolState.Ready)) { var v = Of(r); if (v == null || v.ById) continue; var mine = l.Where(d => (d.TrimEnd('\\') + "\\").StartsWith(r.Path + "\\", StringComparison.OrdinalIgnoreCase)).ToList(); if (mine.Count > 0) { Sync(r, v, mine); Tell(false); } } } catch (Exception ex) { Kit.Log("색인: " + ex.Message); } }); Wake(); }
    }
}

// 파일 관리자의 '위치' 계층 — 로컬 · 압축 파일 안 · 서버(SFTP · FTP · WebDAV) · 레지스트리 · 휴대폰(ADB · MTP) · 모음을 같은 방식으로 다룬다.
// 위치 표기:
//   pc:                         내 PC (드라이브 · 기기 · 서버 · 모음)
//   C:\폴더 · \\서버\공유        로컬 · 네트워크
//   arc:C:\a.zip|안/폴더        압축 파일 안 (zip · 7z · rar · tar · iso …)
//   net:사이트 이름|/경로        서버
//   reg:HKCU\Software           레지스트리
//   adb:번호:/경로 · mtp:기기\…  휴대폰
//   set:이름                     모음 (여러 곳의 파일을 한 목록으로) · 찾기 결과
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using NowKit;

namespace MapNow
{
    /// <summary>목록의 한 줄</summary>
    public sealed class VItem
    {
        public string Name, Path;
        public bool Dir, Up;
        /// <summary>크기 (폴더는 재기 전 -1)</summary>
        public long Size = -1;
        public DateTime Time, Created, Accessed;
        public uint Attr;
        /// <summary>레지스트리 값 내용 · 압축된 크기 · 드라이브 설명처럼 곳마다 다른 덧글</summary>
        public string Extra;
        public double Bar = -1;
        public object Tag;
        string _ext;
        public string Ext => _ext ?? (_ext = Dir ? "" : ExtOf(Name));
        public bool Hidden => (Attr & Native.A_HIDDEN) != 0;
        /// <summary>다른 곳을 가리키는 것 (정션 · 심볼릭 링크). OneDrive 폴더처럼 표시만 붙은 것은 아님</summary>
        public bool Link { get { if ((Attr & Native.A_REPARSE) == 0) return false; if (_link == null) _link = Vfs.KindOf(Path) != Place.Local || Native.IsLink(Path); return _link.Value; } set => _link = value; } bool? _link;
        public static string ExtOf(string n) { int i = n.LastIndexOf('.'); return i > 0 && i < n.Length - 1 ? n.Substring(i + 1).ToLowerInvariant() : ""; }
        public string Base => Dir || Ext.Length == 0 ? Name : Name.Substring(0, Name.Length - Ext.Length - 1);
        public override string ToString() => Path;
    }

    public enum Place { Home, Local, Archive, Net, Registry, Device, Set, Bin, Recent, Lib }

    public static class Vfs
    {
        public static Place KindOf(string loc)
        {
            if (string.IsNullOrEmpty(loc) || loc == "pc:") return Place.Home;
            if (loc.StartsWith("arc:")) return Place.Archive;
            if (loc.StartsWith("net:")) return Place.Net;
            if (loc.StartsWith("reg:")) return Place.Registry;
            if (loc.StartsWith("set:")) return Place.Set; if (loc.StartsWith("bin:")) return Place.Bin; if (loc.StartsWith("recent:")) return Place.Recent; if (loc.StartsWith("lib:")) return Place.Lib;
            if (Device.Is(loc)) return Place.Device;
            return Place.Local;
        }
        /// <summary>파일을 만들고 지울 수 있는 곳인지</summary>
        public static bool Writable(string loc)
        {
            switch (KindOf(loc))
            {
                case Place.Local: case Place.Net: case Place.Device: case Place.Registry: return true;
                case Place.Archive: return ArcFile(loc).EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                default: return false;
            }
        }

        // ── 표기 다루기 ──
        public static string ArcFile(string loc) { var s = loc.Substring(4); int i = s.LastIndexOf('|'); return i < 0 ? s : s.Substring(0, i); }
        public static string ArcInner(string loc) { int i = loc.LastIndexOf('|'); return i < 0 ? "" : loc.Substring(i + 1).Trim('/'); }
        public static string NetSite(string loc) { var s = loc.Substring(4); int i = s.IndexOf('|'); return i < 0 ? s : s.Substring(0, i); }
        public static string NetPath(string loc) { int i = loc.IndexOf('|'); return i < 0 ? "/" : loc.Substring(i + 1); }

        /// <summary>사용자가 친 글을 위치로 (환경 변수 · 상대 경로 · 서버 주소 · 압축 파일)</summary>
        public static string Normalize(string text, string cur = null)
        {
            string s = Environment.ExpandEnvironmentVariables((text ?? "").Trim().Trim('"'));
            if (s.Length == 0) return cur ?? "pc:";
            if (s.StartsWith("file:///")) s = Uri.UnescapeDataString(s.Substring(8)).Replace('/', '\\');
            foreach (var p in new[] { "pc:", "bin:", "recent:", "lib:", "arc:", "net:", "reg:", "set:", "adb:", "mtp:", "::" }) if (s.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return s.Length > 3 && s.EndsWith("\\") && p == "reg:" ? s.TrimEnd('\\') : s;
            foreach (var h in new[] { "HKCU", "HKLM", "HKCR", "HKU", "HKCC", "HKEY_" }) if (s.StartsWith(h, StringComparison.OrdinalIgnoreCase) && (s.Length == h.Length || s[h.Length] == '\\' || h == "HKEY_")) return "reg:" + s.TrimEnd('\\');
            if (s.StartsWith("~")) s = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + s.Substring(1);
            s = s.Replace('/', '\\');
            if (s.Length == 2 && s[1] == ':') s += "\\";
            bool rooted = s.StartsWith("\\\\") || (s.Length > 2 && s[1] == ':');
            if (!rooted)
            {
                if (cur == null || KindOf(cur) != Place.Local) return cur ?? "pc:";
                s = s.StartsWith("\\") ? Path.GetPathRoot(cur) + s.TrimStart('\\') : Path.Combine(cur, s);
            }
            try { s = Path.GetFullPath(s); } catch { }
            if (s.Length > 3) s = s.TrimEnd('\\');
            if (File.Exists(s) && ZipNow.Archive.IsArchive(s)) return "arc:" + s + "|";
            return s;
        }

        public static string Parent(string loc)
        {
            switch (KindOf(loc))
            {
                case Place.Home: return null;
                case Place.Local:
                {
                    var s = loc.TrimEnd('\\');
                    if (s.StartsWith("\\\\")) { var p = s.Substring(2).Split('\\'); return p.Length <= 1 ? "pc:" : s.Substring(0, s.LastIndexOf('\\')); }
                    int i = s.LastIndexOf('\\');
                    return i < 0 ? "pc:" : i == 2 ? s.Substring(0, 3) : s.Substring(0, i);
                }
                case Place.Archive:
                {
                    var inner = ArcInner(loc); var f = ArcFile(loc);
                    if (inner.Length == 0) return Path.GetDirectoryName(f);
                    int i = inner.LastIndexOf('/');
                    return "arc:" + f + "|" + (i < 0 ? "" : inner.Substring(0, i));
                }
                case Place.Bin: return loc.Length > 4 ? "bin:" : "pc:"; case Place.Lib: return loc.Length > 4 ? "lib:" : "pc:";
                case Place.Net: { var p = NetPath(loc); return p == "/" || p.Length == 0 ? "pc:" : "net:" + NetSite(loc) + "|" + ClientNow.RPath.Parent(p); }
                case Place.Registry: { var s = loc.Substring(4); if (s.Length == 0) return "pc:"; int i = s.LastIndexOf('\\'); return "reg:" + (i < 0 ? "" : s.Substring(0, i)); }
                case Place.Device:
                {
                    if (loc.StartsWith("adb:"))
                    {
                        int c = loc.IndexOf(":/", 4); if (c < 0) return "pc:";
                        var p = loc.Substring(c + 1);
                        if (p == "/storage/emulated/0" || p.LastIndexOf('/') <= 0 || (p.StartsWith("/storage/") && p.Count(x => x == '/') == 2)) return "pc:";
                        return loc.Substring(0, c + 1) + p.Substring(0, p.LastIndexOf('/'));
                    }
                    int k = loc.TrimEnd('\\').LastIndexOf('\\'); return k < 0 ? "pc:" : loc.Substring(0, k);
                }
                default: return "pc:";
            }
        }

        public static string Join(string loc, string name)
        {
            switch (KindOf(loc))
            {
                case Place.Local: return loc.EndsWith("\\") ? loc + name : loc + "\\" + name;
                case Place.Archive: { var i = ArcInner(loc); return "arc:" + ArcFile(loc) + "|" + (i.Length > 0 ? i + "/" : "") + name; }
                case Place.Net: return "net:" + NetSite(loc) + "|" + ClientNow.RPath.Join(NetPath(loc), name);
                case Place.Registry: return loc.Length == 4 ? loc + name : loc + "\\" + name;
                case Place.Device: return loc.StartsWith("adb:") ? loc.TrimEnd('/') + "/" + name : loc.TrimEnd('\\') + "\\" + name;
                default: return name;
            }
        }

        /// <summary>탭 · 제목에 쓸 짧은 이름</summary>
        public static string Title(string loc)
        {
            switch (KindOf(loc))
            {
                case Place.Home: return I18n.T("내 PC");
                case Place.Local: { var s = loc.TrimEnd('\\'); int i = s.LastIndexOf('\\'); return s.Length <= 2 ? s : s.Substring(i + 1); }
                case Place.Archive: { var i = ArcInner(loc); return i.Length == 0 ? Path.GetFileName(ArcFile(loc)) : i.Substring(i.LastIndexOf('/') + 1); }
                case Place.Net: { var p = NetPath(loc); return p == "/" || p.Length == 0 ? NetSite(loc) : ClientNow.RPath.Name(p); }
                case Place.Registry: { var s = loc.Substring(4); return s.Length == 0 ? I18n.T("레지스트리") : s.Substring(s.LastIndexOf('\\') + 1); }
                case Place.Set: return loc.Substring(4); case Place.Recent: return I18n.T("최근 파일"); case Place.Lib: return loc.Length <= 4 ? I18n.T("라이브러리") : WinLists.LibName(loc.Substring(4)); case Place.Bin: return loc.Length <= 4 ? I18n.T("휴지통") : loc.Substring(loc.LastIndexOf('\\') + 1);
                default: { var s = loc.TrimEnd('/', '\\'); int i = Math.Max(s.LastIndexOf('/'), s.LastIndexOf('\\')); return i < 0 ? s.Substring(4) : s.Substring(i + 1); }
            }
        }

        /// <summary>길 표시줄 조각: (보일 이름, 위치) — 앞에서 뒤로</summary>
        public static List<(string text, string loc)> Crumbs(string loc)
        {
            var r = new List<(string, string)>();
            string cur = loc;
            for (int guard = 0; cur != null && guard < 64; guard++)
            {
                r.Add((Title(cur), cur));
                if (KindOf(cur) == Place.Home) break;
                cur = Parent(cur);
            }
            r.Reverse();
            return r;
        }

        // ═══════════ 목록 ═══════════
        public static List<VItem> List(string loc, CancellationToken ct)
        {
            switch (KindOf(loc))
            {
                case Place.Home: return HomeItems();
                case Place.Local: return LocalItems(loc, ct);
                case Place.Archive: return ArcItems(loc);
                case Place.Net: return Net.With(NetSite(loc), r => r.List(NetPath(loc)).Select(x => new VItem { Name = x.Name, Path = Join(loc, x.Name), Dir = x.IsDir, Size = x.IsDir ? -1 : x.Size, Time = x.MTime == DateTime.MinValue ? default(DateTime) : x.MTime.ToLocalTime(), Attr = x.ReadOnly ? Native.A_READONLY : 0 }).ToList());
                case Place.Registry: return Reg.List(loc);
                case Place.Device: return DeviceItems(loc);
                case Place.Bin: return Bin.Items(); case Place.Recent: return WinLists.Recent(ct); case Place.Lib: return WinLists.LibItems(loc.Substring(4), ct);
                case Place.Set: return Sets.Items(loc.Substring(4), ct);
            }
            return new List<VItem>();
        }

        // 드라이브 물어보기: 끊긴 네트워크 드라이브 · 잠든 디스크는 수십 초도 걸림 → 0.4초만 기다리고, 늦는 것은 전에 본 것(없으면 '확인 중')으로 보인 뒤 답이 오면 DriveRev 로 알림
        static readonly Dictionary<string, (System.Threading.Tasks.Task<VItem> run, VItem last)> _drv = new Dictionary<string, (System.Threading.Tasks.Task<VItem>, VItem)>(); public static int DriveRev;
        static List<VItem> Drives_()
        {
            var ds = DriveInfo.GetDrives(); var run = new List<(DriveInfo d, System.Threading.Tasks.Task<VItem> t)>(); lock (_drv) foreach (var d in ds) { var x = d; _drv.TryGetValue(d.Name, out var o); var t = o.run != null && !o.run.IsCompleted ? o.run : System.Threading.Tasks.Task.Run(() => Drive_(x)); _drv[d.Name] = (t, o.last); run.Add((d, t)); }
            return Drives_(run.Select(x => (x.d.Name, x.t)).ToList(), 400);
        }
        internal static List<VItem> Drives_(List<(string name, System.Threading.Tasks.Task<VItem> t)> run, int ms)
        {
            try { System.Threading.Tasks.Task.WaitAll(run.Select(x => (System.Threading.Tasks.Task)x.t).ToArray(), ms); } catch (AggregateException) { } var r = new List<VItem>(); foreach (var (n, t) in run)
            {
                if (t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) { lock (_drv) _drv[n] = (null, t.Result); r.Add(t.Result); continue; } VItem last; lock (_drv) last = _drv.TryGetValue(n, out var o) ? o.last : null;
                r.Add(last ?? new VItem { Name = n.TrimEnd('\\'), Path = n, Dir = true, Size = -1, Extra = I18n.T("확인 중…"), Bar = -1, Tag = "drive" }); var nn = n; t.ContinueWith(x => { if (x.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) lock (_drv) _drv[nn] = (null, x.Result); Interlocked.Increment(ref DriveRev); });
            }
            return r;
        }
        static VItem Drive_(DriveInfo d)
        {
            string lab = ""; long total = 0, free = 0; bool ready = false;
            try { ready = d.IsReady; if (ready) { lab = d.VolumeLabel; total = d.TotalSize; free = d.AvailableFreeSpace; } } catch { }
            string kind = "";
            try { kind = ready ? MainForm.KindName(Native.Volume(d.Name).Kind) + " · " + d.DriveFormat : d.DriveType == DriveType.CDRom ? "CD" : I18n.T("준비 안 됨"); } catch { }
            return new VItem { Name = d.Name.TrimEnd('\\') + (lab.Length > 0 ? "  " + lab : ""), Path = d.Name, Dir = true, Size = total > 0 ? total : -1, Extra = kind + (ready ? " · " + I18n.F("{0} 남음", Kit.Size(free)) : ""), Bar = total > 0 ? 1 - (double)free / total : -1, Tag = "drive" };
        }
        static List<VItem> HomeItems()
        {
            var r = new List<VItem>(); if (App.Test.Length > 0) { foreach (var p in App.FakeDrives) r.Add(new VItem { Name = Path.GetFileName(p), Path = p, Dir = true, Size = 500L << 30, Extra = "SSD", Bar = 0.4, Tag = "drive" }); }   // 시험에서는 사용자의 드라이브 · 폴더 · 휴대폰 이름이 화면에 나오지 않게
            else r.AddRange(Drives_());
            foreach (var (n, p) in KnownFolders()) r.Add(new VItem { Name = n, Path = p, Dir = true, Extra = p, Tag = "folder" });
            foreach (var s in ClientNow.Sites.All) r.Add(new VItem { Name = s.Name, Path = "net:" + s.Name + "|" + (s.Path.Length > 0 ? s.Path : ""), Dir = true, Extra = I18n.T(ClientNow.Site.ProtoLabel(s.Proto)) + " · " + s.Host, Tag = "server" });
            foreach (var n in Sets.Names()) r.Add(new VItem { Name = n, Path = "set:" + n, Dir = true, Extra = I18n.F("모음 · {0}개 항목", Sets.Count(n)), Tag = "set" });
            foreach (var d in DeviceCache) r.Add(new VItem { Name = d.name, Path = d.loc, Dir = true, Extra = d.loc.StartsWith("adb:") ? "ADB" : "MTP", Tag = "phone" });
            r.Add(new VItem { Name = I18n.T("휴지통"), Path = "bin:", Dir = true, Extra = I18n.T("지운 파일을 되살리거나 비우기"), Tag = "bin" });
            r.Add(new VItem { Name = I18n.T("최근 파일"), Path = "recent:", Dir = true, Extra = I18n.T("Windows 에서 최근에 연 파일"), Tag = "recent" }); if (WinLists.Libs().Count > 0) r.Add(new VItem { Name = I18n.T("라이브러리"), Path = "lib:", Dir = true, Extra = string.Join(" · ", WinLists.Libs().Select(WinLists.LibName)), Tag = "lib" });
            r.Add(new VItem { Name = I18n.T("레지스트리"), Path = "reg:", Dir = true, Extra = "Windows Registry", Tag = "reg" });
            return r;
        }

        public static List<(string, string)> KnownFolders()
        {
            var r = new List<(string, string)>();
            void A(string n, string p) { if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) r.Add((I18n.T(n), p)); }
            if (App.Test.Length > 0) { foreach (var p in App.FakeDrives.Where(Directory.Exists).SelectMany(Directory.GetDirectories).Take(5)) r.Add((Path.GetFileName(p), p)); return r; }
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            A("바탕 화면", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            string dl = null;
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders")) dl = Environment.ExpandEnvironmentVariables(k?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string ?? ""); } catch { }
            A("다운로드", string.IsNullOrEmpty(dl) ? Path.Combine(home, "Downloads") : dl);
            A("문서", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            A("사진", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            A("동영상", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
            A("음악", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
            return r;
        }

        /// <summary>휴대폰 목록은 느려서(adb · MTP) 뒤에서 한 번 읽어 둔 것을 씀</summary>
        public static volatile List<(string name, string loc)> DeviceCache = new List<(string, string)>();
        static int _devBusy;
        public static void RefreshDevices(Action done)
        {
            if (App.Test.Length > 0) return; if (Interlocked.Exchange(ref _devBusy, 1) == 1) return;
            var th = new Thread(() =>
            {
                var l = new List<(string, string)>();
                try { if (Adb.Pref && Adb.Exe != null) foreach (var d in Adb.Devices()) foreach (var (n, p) in Adb.Storages(d.Serial)) l.Add((d.Model + " · " + n, "adb:" + d.Serial + ":" + p)); } catch (Exception ex) { Kit.Log("ADB 목록 실패: " + ex.Message); }
                try { foreach (var m in Device.List()) l.Add((m.Substring(4), m)); } catch (Exception ex) { Kit.Log("MTP 목록 실패: " + ex.Message); }
                bool changed = !l.SequenceEqual(DeviceCache);
                DeviceCache = l; _devBusy = 0;
                if (changed) done?.Invoke();
            }) { IsBackground = true, Name = "devices" };
            th.SetApartmentState(ApartmentState.STA); th.Start();
        }

        public static VItem From(string dir, Native.WIN32_FIND_DATA d) => new VItem
        {
            Name = d.Name, Path = (dir.EndsWith("\\") ? dir : dir + "\\") + d.Name, Dir = (d.Attr & Native.A_DIR) != 0, Attr = d.Attr,
            Size = (d.Attr & Native.A_DIR) != 0 ? -1 : ((long)d.SizeHigh << 32) | d.SizeLow,
            Time = Ft(d.Written), Created = Ft(d.Created), Accessed = Ft(d.Accessed), Link = Native.IsLink(d),
        };
        public static DateTime Ft(long t) { try { return t <= 0 ? default(DateTime) : DateTime.FromFileTime(t); } catch { return default(DateTime); } }

        static List<VItem> LocalItems(string loc, CancellationToken ct)
        {
            if (loc.StartsWith("\\\\") && loc.TrimEnd('\\').Count(c => c == '\\') == 2) return Shares(loc.TrimEnd('\\'));
            var r = new List<VItem>();
            foreach (var d in Native.List(loc)) { r.Add(From(loc, d)); if ((r.Count & 1023) == 0) ct.ThrowIfCancellationRequested(); }
            return r;
        }

        /// <summary>\\서버 의 공유 폴더 (net view)</summary>
        static List<VItem> Shares(string server)
        {
            var r = new List<VItem>();
            int resume = 0, res = NetShareEnum(server, 1, out IntPtr buf, -1, out int n, out _, ref resume);
            if (res != 0) throw new IOException(new System.ComponentModel.Win32Exception(res).Message);
            try
            {
                int sz = System.Runtime.InteropServices.Marshal.SizeOf(typeof(SHARE1));
                for (int i = 0; i < n; i++)
                {
                    var s = (SHARE1)System.Runtime.InteropServices.Marshal.PtrToStructure(buf + i * sz, typeof(SHARE1));
                    if ((s.type & 0xFF) == 0 && !s.name.EndsWith("$")) r.Add(new VItem { Name = s.name, Path = server + "\\" + s.name, Dir = true, Extra = s.remark });
                }
            }
            finally { NetApiBufferFree(buf); }
            return r;
        }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        struct SHARE1 { public string name; public uint type; public string remark; }
        [System.Runtime.InteropServices.DllImport("netapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int NetShareEnum(string server, int level, out IntPtr buf, int max, out int read, out int total, ref int resume);
        [System.Runtime.InteropServices.DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr b);

        // ── 압축 파일 (목록은 파일 시각이 바뀔 때까지 기억) ──
        static readonly Dictionary<string, (DateTime t, long n, ZipNow.Arc arc)> _arcs = new Dictionary<string, (DateTime, long, ZipNow.Arc)>(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, string> ArcPass = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static ZipNow.Arc OpenArc(string file)
        {
            var fi = new FileInfo(file);
            lock (_arcs) if (_arcs.TryGetValue(file, out var c) && c.t == fi.LastWriteTimeUtc && c.n == fi.Length) return c.arc;
            ArcPass.TryGetValue(file, out var pw);
            var a = ZipNow.Archive.Open(file, pw); if (a.Broken != null) OpLog.Add(I18n.F("압축 파일을 다 읽지 못했습니다: {0} — {1}", Path.GetFileName(file), I18n.T(a.Broken)), true);
            lock (_arcs) { if (_arcs.Count > 12) _arcs.Clear(); _arcs[file] = (fi.LastWriteTimeUtc, fi.Length, a); }
            return a;
        }
        static List<VItem> ArcItems(string loc)
        {
            string f = ArcFile(loc), inner = ArcInner(loc), pre = inner.Length > 0 ? inner + "/" : "";
            var a = OpenArc(f);
            var dirs = new Dictionary<string, VItem>(StringComparer.OrdinalIgnoreCase);
            var r = new List<VItem>();
            foreach (var e in a.Entries)
            {
                string n = e.Name.Replace('\\', '/').TrimStart('/'); if (n.StartsWith("./")) n = n.Substring(2);
                if (!n.StartsWith(pre, StringComparison.OrdinalIgnoreCase)) continue;
                string rest = n.Substring(pre.Length).TrimEnd('/'); if (rest.Length == 0) continue;
                int i = rest.IndexOf('/');
                if (i >= 0 || e.IsDir)
                {
                    string dn = i >= 0 ? rest.Substring(0, i) : rest;
                    if (!dirs.TryGetValue(dn, out var v)) { dirs[dn] = v = new VItem { Name = dn, Path = "arc:" + f + "|" + pre + dn, Dir = true, Size = 0 }; r.Add(v); }
                    if (!e.IsDir) v.Size += Math.Max(0, e.USize);
                    if (e.Time > v.Time) v.Time = e.Time;
                }
                else r.Add(new VItem { Name = rest, Path = "arc:" + f + "|" + pre + rest, Size = e.USize, Time = e.Time, Extra = (e.CSize >= 0 && e.USize > 0 ? (e.CSize * 100 / e.USize) + "%" : "") + (e.Encrypted ? " 🔒" : "") });
            }
            return r;
        }

        static List<VItem> DeviceItems(string loc)
        {
            if (loc.StartsWith("adb:"))
            {
                var m = Adb.Map(loc) ?? throw new IOException(I18n.T("ADB 를 쓸 수 없습니다."));
                Adb.Sh(m.serial, "cd " + ShQ(m.path) + " && stat -c '%F|%s|%Y|%n' .* * 2>/dev/null", out string o, 60000);
                var r = new List<VItem>();
                foreach (var l in o.Split('\n'))
                {
                    var p = l.TrimEnd('\r').Split(new[] { '|' }, 4); if (p.Length < 4 || p[3] == "." || p[3] == ".." || p[3] == "*" || p[3] == ".*") continue;
                    long.TryParse(p[1], out long sz); long.TryParse(p[2], out long mt);
                    bool dir = p[0].Contains("directory");
                    r.Add(new VItem { Name = p[3], Path = loc.TrimEnd('/') + "/" + p[3], Dir = dir, Size = dir ? -1 : sz, Time = mt > 0 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(mt).ToLocalTime() : default(DateTime), Attr = p[3].StartsWith(".") ? Native.A_HIDDEN : 0 });
                }
                if (r.Count == 0 && o.Contains("No such file")) throw new IOException(I18n.F("기기 위치를 찾을 수 없음: {0}", loc));
                return r;
            }
            return Sta(() => Device.Browse(loc).Select(x => new VItem { Name = x.name, Path = loc.TrimEnd('\\') + "\\" + x.name, Dir = x.dir, Size = x.dir ? -1 : x.size, Time = x.time }).ToList());
        }
        public static string ShQ(string s) => "'" + s.Replace("'", "'\\''") + "'";

        /// <summary>셸 COM 은 STA 스레드에서</summary>
        public static T Sta<T>(Func<T> f)
        {
            T r = default(T); Exception err = null;
            var th = new Thread(() => { try { r = f(); } catch (Exception ex) { err = ex; } }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join();
            if (err != null) throw new IOException(err.Message, err);
            return r;
        }

        /// <summary>파일을 PC 의 임시 폴더로 (보기 · 열기 · 기기에서 서버로 같은 두 단계 복사)</summary>
        public static string Fetch(VItem it, CancellationToken ct)
        {
            if (KindOf(it.Path) == Place.Local) return it.Path;
            string dir = Path.Combine(TempRoot, Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            Ops.ToLocal(new[] { it }, dir, null, ct);
            string f = Path.Combine(dir, it.Name);
            return File.Exists(f) || Directory.Exists(f) ? f : Directory.GetFileSystemEntries(dir).FirstOrDefault() ?? throw new IOException(I18n.F("찾을 수 없음: {0}", it.Name));
        }
        public static string TempRoot => Path.Combine(Path.GetTempPath(), "SwiftHaul-view");
        public static void CleanTemp() { try { if (Directory.Exists(TempRoot)) foreach (var d in Directory.GetDirectories(TempRoot)) if (Directory.GetCreationTimeUtc(d) < DateTime.UtcNow.AddHours(-12)) try { Directory.Delete(d, true); } catch { } } catch { } }
    }

    // ═══════════ 서버 연결 (사이트마다 하나, 동시 전송은 복제) ═══════════
    public static class Net
    {
        static readonly Dictionary<string, ClientNow.IRemote> _live = new Dictionary<string, ClientNow.IRemote>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, object> _locks = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        /// <summary>저장하지 않은 비밀번호를 물을 곳 (사이트 이름 → 비밀번호, null = 취소)</summary>
        public static Func<string, string> AskPassword;
        static readonly Dictionary<string, string> _pw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        static object LockOf(string site) { lock (_locks) { if (!_locks.TryGetValue(site, out var o)) _locks[site] = o = new object(); return o; } }

        static ClientNow.IRemote Get(string site)
        {
            if (_live.TryGetValue(site, out var r)) { if (r.Alive) return r; try { r.Dispose(); } catch { } _live.Remove(site); }
            var s = ClientNow.Sites.Find(site) ?? throw new IOException(I18n.F("서버 목록에 없음: {0}", site));
            _pw.TryGetValue(site, out var pw);
            if (pw == null && string.IsNullOrEmpty(s.Password) && s.Proto != "sftp") { pw = AskPassword?.Invoke(site); if (pw == null) throw new OperationCanceledException(); }
            try { r = ClientNow.Remotes.Connect(s, pw); }
            catch (Exception) when (pw == null && AskPassword != null && string.IsNullOrEmpty(s.Password)) { pw = AskPassword(site); if (pw == null) throw new OperationCanceledException(); r = ClientNow.Remotes.Connect(s, pw); }
            if (pw != null) _pw[site] = pw;
            return _live[site] = r;
        }

        /// <summary>연결을 잠그고 쓰기. 끊겼으면 한 번 다시 이음</summary>
        public static T With<T>(string site, Func<ClientNow.IRemote, T> f)
        {
            lock (LockOf(site))
            {
                try { return f(Get(site)); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    if (_live.TryGetValue(site, out var r) && !r.Alive) { try { r.Dispose(); } catch { } _live.Remove(site); return f(Get(site)); }
                    throw new IOException(ClientNow.Remotes.Friendly(ex), ex);
                }
            }
        }
        public static void Do(string site, Action<ClientNow.IRemote> f) => With(site, r => { f(r); return 0; });
        public static ClientNow.IRemote Extra(string site) => With(site, r => r.Clone());
        public static bool Live(string site) => _live.TryGetValue(site, out var r) && r.Alive;
        public static void Close(string site) { lock (LockOf(site)) { if (_live.TryGetValue(site, out var r)) { try { r.Dispose(); } catch { } _live.Remove(site); } _pw.Remove(site); } }
    }

    // ═══════════ 레지스트리 ═══════════
    public static class Reg
    {
        static readonly (string s, string l, RegistryHive h)[] Hives =
        {
            ("HKCU", "HKEY_CURRENT_USER", RegistryHive.CurrentUser), ("HKLM", "HKEY_LOCAL_MACHINE", RegistryHive.LocalMachine), ("HKCR", "HKEY_CLASSES_ROOT", RegistryHive.ClassesRoot),
            ("HKU", "HKEY_USERS", RegistryHive.Users), ("HKCC", "HKEY_CURRENT_CONFIG", RegistryHive.CurrentConfig),
        };
        public static RegistryKey Open(string loc, bool write, out string sub)
        {
            var s = loc.StartsWith("reg:") ? loc.Substring(4) : loc; int i = s.IndexOf('\\');
            string hv = i < 0 ? s : s.Substring(0, i); sub = i < 0 ? "" : s.Substring(i + 1);
            var h = Hives.FirstOrDefault(x => string.Equals(x.s, hv, StringComparison.OrdinalIgnoreCase) || string.Equals(x.l, hv, StringComparison.OrdinalIgnoreCase));
            if (h.s == null) throw new IOException(I18n.F("찾을 수 없음: {0}", hv));
            var root = RegistryKey.OpenBaseKey(h.h, RegistryView.Default);
            return sub.Length == 0 ? root : root.OpenSubKey(sub, write);
        }
        public static List<VItem> List(string loc)
        {
            if (loc == "reg:") return Hives.Select(h => new VItem { Name = h.s, Path = "reg:" + h.s, Dir = true, Extra = h.l }).ToList();
            var r = new List<VItem>();
            using (var k = Open(loc, false, out _) ?? throw new IOException(I18n.F("찾을 수 없음: {0}", loc)))
            {
                foreach (var n in k.GetSubKeyNames()) r.Add(new VItem { Name = n, Path = loc + "\\" + n, Dir = true });
                foreach (var n in k.GetValueNames())
                {
                    var kind = k.GetValueKind(n); var v = k.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    r.Add(new VItem { Name = n.Length == 0 ? I18n.T("(기본값)") : n, Path = loc + "\\" + n, Extra = Text(v, kind, 200), Size = SizeOf(v), Tag = (n, kind) });
                }
            }
            return r;
        }
        static long SizeOf(object v) => v is byte[] b ? b.Length : v is string s ? s.Length * 2 : v is int ? 4 : v is long ? 8 : v is string[] a ? a.Sum(x => x.Length * 2 + 2) : 0;
        public static string KindName(RegistryValueKind k) => k == RegistryValueKind.String ? "REG_SZ" : k == RegistryValueKind.DWord ? "REG_DWORD" : k == RegistryValueKind.QWord ? "REG_QWORD" : k == RegistryValueKind.ExpandString ? "REG_EXPAND_SZ" : k == RegistryValueKind.MultiString ? "REG_MULTI_SZ" : k == RegistryValueKind.Binary ? "REG_BINARY" : "REG_NONE";
        public static string Text(object v, RegistryValueKind k, int max)
        {
            string s = v is byte[] b ? string.Join(" ", b.Take(max / 3).Select(x => x.ToString("x2"))) : v is int i ? "0x" + i.ToString("x8") + " (" + unchecked((uint)i) + ")" : v is long l ? "0x" + l.ToString("x") + " (" + unchecked((ulong)l) + ")" : v is string[] a ? string.Join(" ⏎ ", a) : Convert.ToString(v);
            return s.Length > max ? s.Substring(0, max) + "…" : s;
        }
        /// <summary>글을 형식에 맞는 값으로 (16진은 0x, 여러 줄은 줄바꿈)</summary>
        public static object Parse(string text, RegistryValueKind k)
        {
            text = text ?? "";
            ulong Num() { var s = text.Trim().Split(' ')[0]; return s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? Convert.ToUInt64(s.Substring(2), 16) : ulong.Parse(s); }
            switch (k)
            {
                case RegistryValueKind.DWord: return unchecked((int)(uint)Num());
                case RegistryValueKind.QWord: return unchecked((long)Num());
                case RegistryValueKind.MultiString: return text.Replace("\r\n", "\n").Split('\n');
                case RegistryValueKind.Binary: { var h = new string(text.Where(Uri.IsHexDigit).ToArray()); if (h.Length % 2 == 1) throw new FormatException(I18n.T("16진수 자리가 맞지 않습니다.")); var b = new byte[h.Length / 2]; for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(h.Substring(i * 2, 2), 16); return b; }
                default: return text;
            }
        }
        public static void Export(string loc, string file) { var s = loc.Substring(4); foreach (var h in Hives) if (s.StartsWith(h.s + "\\") || s == h.s) s = h.l + s.Substring(h.s.Length); if (Kit.Run("reg.exe", "export " + Kit.Quote(s) + " " + Kit.Quote(file) + " /y", out var o, 60000) != 0) throw new IOException(o.Trim()); }
        public static void Delete(VItem it)
        {
            string loc = it.Path; string par = Vfs.Parent(loc);
            if (it.Dir) { using (var k = Open(par, true, out _) ?? throw new UnauthorizedAccessException()) k.DeleteSubKeyTree(it.Name); }
            else { var (n, _) = ((string, RegistryValueKind))it.Tag; using (var k = Open(loc.Substring(0, loc.Length - n.Length - 1), true, out _) ?? throw new UnauthorizedAccessException()) k.DeleteValue(n); }
        }
        /// <summary>키 · 값 복사 (이름 바꾸기 = 복사 후 지우기)</summary>
        public static void Copy(VItem it, string dstLoc, string name)
        {
            using (var d = Open(dstLoc, true, out _) ?? throw new UnauthorizedAccessException())
            {
                if (!it.Dir) { var (n, k) = ((string, RegistryValueKind))it.Tag; using (var s = Open(it.Path.Substring(0, it.Path.Length - n.Length - 1), false, out _)) d.SetValue(name, s.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames), k); return; }
                if ((dstLoc + "\\").StartsWith(it.Path + "\\", StringComparison.OrdinalIgnoreCase)) throw new IOException(I18n.F("폴더를 그 안으로 복사 · 이동할 수 없습니다: {0}", it.Name));
                using (var s = Open(it.Path, false, out _)) using (var t = d.CreateSubKey(name)) Tree(s, t);
            }
        }
        static void Tree(RegistryKey s, RegistryKey d)
        {
            foreach (var n in s.GetValueNames()) d.SetValue(n, s.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames), s.GetValueKind(n));
            foreach (var n in s.GetSubKeyNames()) using (var a = s.OpenSubKey(n)) using (var b = d.CreateSubKey(n)) if (a != null) Tree(a, b);
        }
    }

    // ═══════════ 모음 (여러 곳의 파일을 한 목록으로) · 찾기 결과 ═══════════
    public static class Sets
    {
        static Dictionary<string, List<string>> _m;
        static readonly HashSet<string> _temp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // 저장하지 않는 것 (찾기 결과)
        static string FilePath => Path.Combine(Kit.DataDir, "sets.json");
        static Dictionary<string, List<string>> M
        {
            get
            {
                if (_m != null) return _m;
                var m = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                try { if (File.Exists(FilePath)) foreach (var kv in MiniJson.Obj(MiniJson.Parse(File.ReadAllText(FilePath)))) m[kv.Key] = MiniJson.Arr(kv.Value).OfType<string>().ToList(); } catch (Exception ex) { Kit.Log("모음 읽기 실패: " + ex.Message); }
                return _m = m;
            }
        }
        static void Save() { try { File.WriteAllText(FilePath, MiniJson.Write(M.Where(x => !_temp.Contains(x.Key)).ToDictionary(x => x.Key, x => (object)x.Value.Cast<object>().ToList())), new UTF8Encoding(false)); } catch (Exception ex) { Kit.Log("모음 저장 실패: " + ex.Message); } }
        public static void Reload() { _m = null; }
        public static List<string> Names() { lock (M) return M.Keys.Where(k => !_temp.Contains(k)).OrderBy(x => x).ToList(); }
        public static int Count(string n) { lock (M) return M.TryGetValue(n, out var l) ? l.Count : 0; }
        public static void Add(string n, IEnumerable<string> paths) { lock (M) { if (!M.TryGetValue(n, out var l)) M[n] = l = new List<string>(); var h = new HashSet<string>(l, StringComparer.OrdinalIgnoreCase); foreach (var p in paths) if (h.Add(p)) l.Add(p); Save(); } }
        public static void Remove(string n, IEnumerable<string> paths) { lock (M) { if (!M.TryGetValue(n, out var l)) return; var h = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase); l.RemoveAll(h.Contains); Save(); } }
        public static void Drop(string n) { lock (M) { M.Remove(n); _temp.Remove(n); Save(); } }
        /// <summary>찾기 결과처럼 저장하지 않는 목록</summary>
        public static void PutTemp(string n, IEnumerable<string> paths) { lock (M) { _temp.Add(n); M[n] = paths.ToList(); } }
        public static List<VItem> Items(string n, CancellationToken ct)
        {
            List<string> l; lock (M) l = M.TryGetValue(n, out var x) ? x.ToList() : throw new IOException(I18n.F("찾을 수 없음: {0}", n));
            var r = new List<VItem>();
            foreach (var p in l)
            {
                ct.ThrowIfCancellationRequested();
                if (Vfs.KindOf(p) != Place.Local) { r.Add(new VItem { Name = Vfs.Title(p), Path = p, Extra = Vfs.Parent(p) }); continue; }
                if (!Native.Stat(p, out var d)) { r.Add(new VItem { Name = Vfs.Title(p), Path = p, Extra = "⚠ " + I18n.T("없어짐") + " · " + Vfs.Parent(p) }); continue; }
                bool dir = (d.Attr & Native.A_DIR) != 0;
                r.Add(new VItem { Name = Vfs.Title(p), Path = p, Dir = dir, Attr = d.Attr, Size = dir ? -1 : ((long)d.SizeHigh << 32) | d.SizeLow, Time = Vfs.Ft(d.Written), Created = Vfs.Ft(d.Created), Accessed = Vfs.Ft(d.Accessed), Extra = Vfs.Parent(p) });
            }
            return r;
        }
    }
}

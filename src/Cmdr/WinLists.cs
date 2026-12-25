// 탐색기가 알고 있는 목록을 읽기만: 빠른 실행(고정 · 자주) · 최근 파일 · 라이브러리. 시험에서는 지어낸 폴더만 봄
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Xml;
using NowKit;

namespace MapNow
{
    public static class WinLists
    {
        static string Env(string n) => App.Test.Length > 0 ? Environment.GetEnvironmentVariable(n) ?? "" : null; public static bool On { get => Kit.GetBool("fm.quick", true); set => Kit.Set("fm.quick", value); }

        // ── 최근 파일: 최근 항목 폴더의 바로 가기 ──
        public static List<VItem> Recent(CancellationToken ct = default(CancellationToken), int max = 100)
        {
            var dir = Env("SWIFT_TEST_RECENT") ?? Environment.GetFolderPath(Environment.SpecialFolder.Recent); var r = new List<VItem>(); if (dir.Length == 0 || !Directory.Exists(dir)) return r; var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in new DirectoryInfo(dir).GetFiles("*.lnk").OrderByDescending(f => f.LastWriteTimeUtc).Take(max * 3))
            {
                ct.ThrowIfCancellationRequested(); string t; try { t = Vfs.Sta(() => ShellLink.Target(l.FullName)); } catch (Exception) { continue; } if (string.IsNullOrEmpty(t) || Vfs.KindOf(t) != Place.Local || !seen.Add(t)) continue; var v = new VItem { Name = Path.GetFileName(t.TrimEnd('\\')), Path = t, Accessed = l.LastWriteTime, Extra = Path.GetDirectoryName(t) }; if (v.Name.Length == 0) continue;
                // 네트워크의 것은 있는지 확인하지 않음 (꺼진 서버를 기다리게 되므로)
                if (!t.StartsWith(@"\\") && !Far(t)) { if (!Native.Stat(t, out var d) || (d.Attr & Native.A_DIR) != 0) continue; v.Attr = d.Attr; v.Size = ((long)d.SizeHigh << 32) | d.SizeLow; v.Time = Vfs.Ft(d.Written); v.Created = Vfs.Ft(d.Created); } r.Add(v); if (r.Count >= max) break;
            }
            return r;
        }
        static bool Far(string p) { try { return new DriveInfo(p.Substring(0, 1)).DriveType == DriveType.Network; } catch (ArgumentException) { return true; } }

        // ── 빠른 실행: 고정한 폴더 · 자주 가는 폴더 ──
        static volatile List<(string name, string path)> _pins = new List<(string, string)>(); static int _busy; public static List<(string name, string path)> Pins => On ? _pins : new List<(string, string)>();
        /// <summary>뒤에서 다시 읽고, 바뀌었으면 알려 줌</summary>
        public static void Refresh(Action changed) { if (!On || Interlocked.Exchange(ref _busy, 1) == 1) return; ThreadPool.QueueUserWorkItem(_ => { try { var l = Read(); if (!l.SequenceEqual(_pins)) { _pins = l; changed?.Invoke(); } } catch (Exception ex) { Kit.Log("빠른 실행: " + ex.GetType().Name); } finally { _busy = 0; } }); }
        static List<(string, string)> Read()
        {
            var test = Env("SWIFT_TEST_PINS"); if (test != null) return test.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(p => (Path.GetFileName(p), p)).ToList();
            return Vfs.Sta(() => { var r = new List<(string, string)>(); dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic f = sh.NameSpace("shell:::{679f85cb-0220-4080-b29b-5540cc05aab6}"); if (f == null) return r; foreach (dynamic i in f.Items()) { string p = i.Path; if ((bool)i.IsFolder && p != null && p.Length > 2 && (p[1] == ':' || p.StartsWith(@"\\")) && !(p.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))) r.Add(((string)i.Name, p)); } return r; });
        }
        /// <summary>탐색기의 빠른 실행에 고정 · 빼기 (탐색기에도 보임)</summary>
        public static void Pin(string dir, bool on) { if (App.Test.Length > 0) throw new IOException("test"); ShellX.Verb(dir, on ? "pintohome" : "unpinfromhome"); }

        // ── 라이브러리: 폴더 여러 개를 한 이름으로 (바꾸지는 않음) ──
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id, uint fl, IntPtr tok, out IntPtr p);
        static string LibDir => Env("SWIFT_TEST_LIBS") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Libraries");
        static readonly Dictionary<string, string> Ko = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Documents"] = "문서", ["Pictures"] = "사진", ["Music"] = "음악", ["Videos"] = "동영상", ["CameraRoll"] = "카메라 앨범", ["SavedPictures"] = "저장한 사진" };
        public static string LibName(string id) => Ko.TryGetValue(id, out var k) ? I18n.T(k) : id;
        public static List<string> Libs() { try { return Directory.Exists(LibDir) ? Directory.GetFiles(LibDir, "*.library-ms").Select(Path.GetFileNameWithoutExtension).OrderBy(x => x, NameOrder.I).ToList() : new List<string>(); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return new List<string>(); } }
        public static List<string> Folders(string lib)
        {
            var r = new List<string>(); if (lib.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return r; var x = new XmlDocument { XmlResolver = null }; try { using (var rd = XmlReader.Create(Path.Combine(LibDir, lib + ".library-ms"), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null })) x.Load(rd); } catch (Exception ex) when (ex is IOException || ex is XmlException || ex is UnauthorizedAccessException) { return r; }
            foreach (XmlNode n in x.GetElementsByTagName("url")) { var u = n.InnerText.Trim(); if (u.StartsWith("knownfolder:", StringComparison.OrdinalIgnoreCase)) { u = Guid.TryParse(u.Substring(12), out var g) && SHGetKnownFolderPath(ref g, 0, IntPtr.Zero, out var p) == 0 ? Take(p) : null; } if (!string.IsNullOrEmpty(u) && Vfs.KindOf(u) == Place.Local && Path.IsPathRooted(u) && !r.Contains(u, StringComparer.OrdinalIgnoreCase)) r.Add(u.TrimEnd('\\')); } return r;
        }
        static string Take(IntPtr p) { var s = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p); return s; }
        /// <summary>라이브러리의 목록: 안의 폴더들이 여럿이면 합쳐서. 읽지 못한 폴더는 건너뛰되, 하나도 못 읽으면 알림</summary>
        public static List<VItem> LibItems(string lib, CancellationToken ct)
        {
            var r = new List<VItem>(); if (lib.Length == 0) return Libs().Select(l => new VItem { Name = LibName(l), Path = "lib:" + l, Dir = true, Extra = string.Join(" · ", Folders(l)) }).ToList(); IOException er = null; int ok = 0; foreach (var f in Folders(lib)) { ct.ThrowIfCancellationRequested(); try { foreach (var d in Native.List(f)) { var v = Vfs.From(f, d); v.Extra = f; if (!string.Equals(v.Name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) r.Add(v); } ok++; } catch (IOException ex) { er = ex; } } if (ok == 0 && er != null) throw er; return r;
        }
    }
}

// OneDrive 처럼 '온라인에만 있는 파일': 안을 읽으면 내려받게 되므로, 목록 · 그림 · 해시 · 내용 찾기에서는 절대 열지 않음. 읽는 일을 직접 시키면 먼저 물음
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NowKit;

namespace MapNow
{
    public static class Cloud
    {
        public const uint RecallData = 0x400000, RecallOpen = 0x40000, Pinned = 0x80000, Unpinned = 0x100000, Away = RecallData | RecallOpen | Native.A_OFFLINE;
        public static bool Online(uint attr) => attr != Native.INVALID_ATTR && (attr & Away) != 0; public static bool Online(string path) => Native.Stat(path, out var d) && Online(d.Attr); public static bool Online(VItem v) => Online(v.Attr) && !v.Dir && Vfs.KindOf(v.Path) == Place.Local;

        // ── 어디가 OneDrive 폴더인지 ──
        static List<string> _roots; static DateTime _at; public static List<string> Roots
        {
            get
            {
                if (_roots != null && DateTime.UtcNow - _at < TimeSpan.FromMinutes(1)) return _roots; var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase); void A(string p) { if (!string.IsNullOrEmpty(p) && p.Length > 3) r.Add(p.TrimEnd('\\')); }
                if (App.Test.Length > 0) A(Environment.GetEnvironmentVariable("SWIFT_TEST_CLOUD")); else { foreach (var n in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }) A(Environment.GetEnvironmentVariable(n)); try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive\Accounts")) if (k != null) foreach (var n in k.GetSubKeyNames()) using (var a = k.OpenSubKey(n)) A(a?.GetValue("UserFolder") as string); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { } }
                _at = DateTime.UtcNow; return _roots = r.ToList();
            }
        }
        public static bool In(string path) { foreach (var r in Roots) if (path.Length >= r.Length && path.StartsWith(r, StringComparison.OrdinalIgnoreCase) && (path.Length == r.Length || path[r.Length] == '\\')) return true; return false; }
        /// <summary>0 = OneDrive 아님 · 1 = 온라인에만 · 2 = 이 PC 에 있음 · 3 = 항상 이 PC 에</summary>
        public static int State(VItem v) { if (v.Up || Vfs.KindOf(v.Path) != Place.Local || !In(v.Path)) return 0; return (v.Attr & Pinned) != 0 ? 3 : (v.Attr & Away) != 0 || v.Dir && (v.Attr & Unpinned) != 0 ? 1 : 2; }
        public static string Text(VItem v) { int s = State(v); return s == 0 ? "" : I18n.T(s == 1 ? "온라인에만" : s == 2 ? "이 PC 에 있음" : "항상 이 PC 에"); }

        // ── 바꾸기: 표시만 바꾸면 내려받기 · 비우기는 OneDrive 가 함 (다 올라간 것만 비움) ──
        static bool Flag(string p, bool keep) { uint a = Native.GetFileAttributesW(Native.L(p)); if (a == Native.INVALID_ATTR) return false; uint n = keep ? a & ~Unpinned | Pinned : a & ~Pinned | Unpinned; return n == a || Native.SetFileAttributesW(Native.L(p), n & ~(Away | Native.A_DIR | Native.A_REPARSE | Native.A_COMPRESSED | Native.A_ENCRYPTED | Native.A_SPARSE)); }
        public static Job Set(IList<VItem> l, bool keep)
        {
            foreach (var v in l) if (!In(v.Path)) throw new IOException(I18n.F("OneDrive 폴더 안의 것이 아닙니다: {0}", v.Name)); string from = Vfs.Parent(l[0].Path);
            return Ops.Run(I18n.T(keep ? "항상 이 PC 에 두기" : "PC 공간 비우기") + " · " + (l.Count == 1 ? l[0].Name : I18n.F("{0}개 항목", l.Count)), l.Select(v => v.Path), from, job =>
            {
                job.TotalFiles = l.Count; job.ScanDone = true; void Go(string p, bool dir, bool link) { job.Wait(); job.Current = p; if (link) return; if (!Flag(p, keep)) { lock (job.Failed) job.Failed.Add(new FileItem { Src = p, Error = Native.Err(null).Message }); return; } if (dir) foreach (var d in Native.List(p).ToList()) Go(p.TrimEnd('\\') + "\\" + d.Name, (d.Attr & Native.A_DIR) != 0, Native.IsLink(d)); }
                foreach (var v in l) { try { Go(v.Path, v.Dir, v.Link); job.DoneFiles++; } catch (IOException ex) { Ops.Fail(job, v.Path, ex); } } lock (job.Notes) job.Notes.Add(I18n.T(keep ? "내려받기는 OneDrive 가 이어서 합니다." : "다 올라간 파일부터 OneDrive 가 비웁니다. 아직 올라가지 않은 것은 그대로 남습니다."));
            }, from);
        }

        // ── 읽기 전에 묻기 ──
        /// <summary>온라인에만 있는 파일의 수와 크기 (폴더 안까지, 열지 않고 목록만)</summary>
        public static (int n, long size) Count(IEnumerable<VItem> l, int stop = int.MaxValue)
        {
            int n = 0; long z = 0; foreach (var v in l)
            {
                if (Vfs.KindOf(v.Path) != Place.Local) continue; if (!v.Dir) { if (Online(v.Attr) || v.Attr == 0 && Online(v.Path)) { n++; z += Math.Max(0, v.Size); } continue; } if (v.Link || Roots.Count == 0 || !Roots.Any(r => In(v.Path) || r.StartsWith(v.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) continue;
                var st = new Stack<string>(); st.Push(v.Path); while (st.Count > 0 && n < stop) { var q = st.Pop(); try { foreach (var d in Native.List(q)) if ((d.Attr & Native.A_DIR) != 0) { if (!Native.IsLink(d)) st.Push(q.TrimEnd('\\') + "\\" + d.Name); } else if (Online(d.Attr)) { n++; z += ((long)d.SizeHigh << 32) | d.SizeLow; } } catch (IOException) { } }
            }
            return (n, z);
        }
        /// <summary>안을 읽는 일을 시켰는데 온라인에만 있는 것이 섞여 있으면 묻기. true = 해도 됨</summary>
        public static bool Ask(IWin32Window o, IEnumerable<VItem> l) { var (n, z) = Count(l); return n == 0 || Dialogs.Confirm(o, I18n.F("온라인에만 있는 파일이 {0}개 있습니다 ({1}). 이 일을 하려면 모두 내려받아야 합니다.\n\n내려받을까요?", n, Kit.Size(z)), "내려받기", "취소"); }
    }
}

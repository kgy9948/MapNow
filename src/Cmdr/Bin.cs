// 휴지통을 폴더처럼: 드라이브마다 $Recycle.Bin\<내 번호> 의 $I(원래 자리 · 크기 · 지운 때) 와 $R(내용) 을 바로 읽음. 내 것만 보임
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using NowKit;

namespace MapNow
{
    public static class Bin
    {
        public sealed class Entry { public string Info, Data, Orig; public long Size; public DateTime Deleted; public string Name => Path.GetFileName(Orig.TrimEnd('\\')); }
        /// <summary>(시험용) 진짜 휴지통 대신 쓸 폴더</summary>
        public static string TestRoot = App.Test.Length > 0 ? Path.Combine(Kit.DataDir, "test-bin") : null; static string Sid { get { using (var id = WindowsIdentity.GetCurrent()) return id.User.Value; } }
        static IEnumerable<string> Roots() { if (TestRoot != null || App.Test.Length > 0) { if (TestRoot != null) yield return TestRoot; yield break; } foreach (var d in DriveInfo.GetDrives()) { if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue; var p = d.Name + "$Recycle.Bin\\" + Sid; if (Native.IsDir(p)) yield return p; } }
        /// <summary>이 자리의 파일이 휴지통으로 가는지 (네트워크 · 일부 이동식은 바로 지워짐)</summary>
        public static bool Has(string path) { var r = Rule(path); return r.on; }
        /// <summary>그 자리의 휴지통: 쓸 수 있는지 · 한 항목의 최대 크기(모르면 -1). 시험에서 바꿔 끼움</summary>
        public static Func<string, (bool on, long max)> Rule = Rule_; internal static (bool on, long max) Rule_(string path)
        {
            if (TestRoot != null) return Environment.GetEnvironmentVariable("SWIFT_TEST_NOBIN") != null ? (false, 0L) : (true, -1L); if (path.StartsWith(@"\\") || path.Length < 3 || path[1] != ':') return (false, 0); try
            {
                string root = path.Substring(0, 1) + ":\\"; if (new DriveInfo(root).DriveType != DriveType.Fixed || Native.Volume(root).Kind == Native.Kind.Network) return (false, 0);
                foreach (var h in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine }) using (var k = h.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer")) if (k?.GetValue("NoRecycleFiles") is int n && n != 0) return (false, 0);
                var g = new StringBuilder(261); if (GetVolumeNameForVolumeMountPointW(root, g, 261)) { var s = g.ToString(); int a = s.IndexOf('{'), b = s.IndexOf('}'); if (a > 0 && b > a) using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + s.Substring(a, b - a + 1))) { if (k?.GetValue("NukeOnDelete") is int off && off != 0) return (false, 0); if (k?.GetValue("MaxCapacity") is int mb && mb >= 0) return (true, (long)mb << 20); } }
                return (true, -1);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is System.Security.SecurityException) { return (false, 0); }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool GetVolumeNameForVolumeMountPointW(string mp, StringBuilder n, int l);
        /// <summary>휴지통보다 큰지 (폴더는 넘을 때까지만 셈)</summary>
        public static bool TooBig(string path, long max) { if (max < 0) return false; if (!Native.Stat(path, out var s)) return false; if ((s.Attr & Native.A_DIR) == 0) return (((long)s.SizeHigh << 32) | s.SizeLow) > max; if (Native.IsLink(path)) return false; long n = 0; var st = new Stack<string>(); st.Push(path); try { while (st.Count > 0) { var q = st.Pop(); foreach (var d in Native.List(q)) if ((d.Attr & Native.A_DIR) != 0) { if (!Native.IsLink(d)) st.Push(q + "\\" + d.Name); } else if ((n += ((long)d.SizeHigh << 32) | d.SizeLow) > max) return true; } } catch (IOException) { } return false; }

        public static List<Entry> List()
        {
            var r = new List<Entry>(); foreach (var root in Roots()) { IEnumerable<Native.WIN32_FIND_DATA> l; try { l = Native.List(root).ToList(); } catch (IOException) { continue; } var names = new HashSet<string>(l.Select(d => d.Name), StringComparer.OrdinalIgnoreCase); foreach (var d in l) { if (!d.Name.StartsWith("$I", StringComparison.OrdinalIgnoreCase) || !names.Contains("$R" + d.Name.Substring(2))) continue; var e = Read(root + "\\" + d.Name); if (e != null) r.Add(e); } } return r;
        }
        /// <summary>$I 파일: 판(1 · 2) · 크기 · 지운 때 · 원래 경로</summary>
        static Entry Read(string f)
        {
            try { byte[] b; using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { if (s.Length < 28 || s.Length > 70000) return null; b = new byte[s.Length]; int k = 0, n; while (k < b.Length && (n = s.Read(b, k, b.Length - k)) > 0) k += n; } long v = BitConverter.ToInt64(b, 0); int at = v == 2 ? 28 : 24, len = v == 2 ? BitConverter.ToInt32(b, 24) * 2 : 520; if (v != 1 && v != 2 || len < 0) return null; len = Math.Min(len, b.Length - at); var p = Encoding.Unicode.GetString(b, at, len); int z = p.IndexOf('\0'); if (z >= 0) p = p.Substring(0, z); if (p.StartsWith(@"\\?\")) p = p.Substring(4); if (p.Length < 4) return null; return new Entry { Info = f, Data = Path.GetDirectoryName(f) + "\\$R" + Path.GetFileName(f).Substring(2), Orig = p, Size = BitConverter.ToInt64(b, 8), Deleted = Vfs.Ft(BitConverter.ToInt64(b, 16)) }; }
            catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
        }
        public static List<VItem> Items() => List().Select(e => { Native.Stat(e.Data, out var d); bool dir = (d.Attr & Native.A_DIR) != 0; return new VItem { Name = e.Name, Path = "bin:" + e.Data, Dir = dir, Attr = d.Attr & ~Native.A_REPARSE, Size = e.Size, Time = e.Deleted, Created = Vfs.Ft(d.Created), Accessed = Vfs.Ft(d.Accessed), Extra = Path.GetDirectoryName(e.Orig), Tag = e }; }).ToList();

        [DllImport("shell32.dll")] static extern int SHUpdateRecycleBinIcon(); [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern void SHChangeNotify(int e, int f, string a, IntPtr b);
        /// <summary>원래 자리로. 그 자리에 같은 이름이 있으면 건드리지 않고 까닭을 돌려줌 (rename = 옆에 다른 이름으로)</summary>
        public static string Restore(Entry e, bool rename = false)
        {
            string to = e.Orig; if (Native.Exists(to)) { if (!rename) return I18n.F("이미 있음: {0}", to); to = Engine.Unique(to); } var dir = Path.GetDirectoryName(to); try { if (!Native.IsDir(dir)) Directory.CreateDirectory(dir); } catch (Exception ex) { return ex.Message; }
            if (!Native.MoveFileExW(Native.L(e.Data), Native.L(to), Native.MOVEFILE_COPY_ALLOWED)) return Native.Err(null, to).Message; Native.DeleteFileW(Native.L(e.Info)); if (TestRoot == null) { SHUpdateRecycleBinIcon(); SHChangeNotify(Native.IsDir(to) ? 8 : 2, 0x1005, to, IntPtr.Zero); } return null;
        }
        /// <summary>경로로 되살리기 (그 자리에서 지운 것 가운데 when 뒤에 지운 가장 새것)</summary>
        public static int Restore(IList<string> paths, DateTime when, out List<string> bad)
        {
            bad = new List<string>(); int n = 0; var by = List().Where(e => when == DateTime.MinValue || e.Deleted.ToUniversalTime() >= when.AddSeconds(-3)).GroupBy(e => e.Orig, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Deleted).First(), StringComparer.OrdinalIgnoreCase); foreach (var p in paths) { if (!by.TryGetValue(p.TrimEnd('\\'), out var e)) { bad.Add(I18n.F("휴지통에 없음: {0}", p)); continue; } var er = Restore(e); if (er != null) bad.Add(er); else n++; } return n;
        }
        public static void Erase(Entry e) { if (Native.IsDir(e.Data)) Engine.DeleteTree(e.Data); else { Native.SetFileAttributesW(Native.L(e.Data), Native.A_NORMAL); if (!Native.DeleteFileW(Native.L(e.Data))) throw Native.Err(null, e.Name); } Native.DeleteFileW(Native.L(e.Info)); if (TestRoot == null) SHUpdateRecycleBinIcon(); }
        /// <summary>(시험용) 휴지통에 넣기를 흉내: $I · $R 을 만듦</summary>
        internal static void FakePut(string path) { Directory.CreateDirectory(TestRoot); string id = Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant() + Path.GetExtension(path); long n = Native.IsDir(path) ? 0 : new FileInfo(path).Length; var m = new MemoryStream(); var w = new BinaryWriter(m); w.Write(2L); w.Write(n); w.Write(DateTime.UtcNow.ToFileTimeUtc()); w.Write(path.Length + 1); w.Write(Encoding.Unicode.GetBytes(path + "\0")); File.WriteAllBytes(TestRoot + "\\$I" + id, m.ToArray()); if (!Native.MoveFileExW(Native.L(path), Native.L(TestRoot + "\\$R" + id), Native.MOVEFILE_COPY_ALLOWED)) throw Native.Err(null, path); }
    }
}

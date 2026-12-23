// 링크(하드 · 정션 · 심볼릭 · 바로 가기) · 속성 · 시간 · 권한 — 관리자 권한이 필요하면 그 일만 따로 올려서
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using NowKit;

namespace MapNow
{
    public static class Links
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLinkW(string link, string target, IntPtr sa);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle h, StringBuilder b, int n, uint fl);
        /// <summary>종류: 0 바로 가기 · 1 하드 링크 · 2 심볼릭 링크 · 3 정션. 문제가 있으면 글, 됐으면 null</summary>
        public static string Create(int kind, string link, string target)
        {
            bool dir = Native.IsDir(target); if (!Native.Exists(target)) return I18n.F("찾을 수 없음: {0}", target);
            if (kind == 0) { if (!link.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) link += ".lnk"; if (Native.Exists(link)) return I18n.F("이미 있음: {0}", link); ShellLink.Create(link, target); return null; }
            if (Native.Exists(link)) return I18n.F("이미 있음: {0}", link);
            if (kind == 1) { if (dir) return I18n.T("하드 링크는 파일에만 만들 수 있습니다 (폴더는 정션)."); if (!Native.SameVolume(Path.GetDirectoryName(link), target)) return I18n.T("하드 링크는 같은 드라이브 안에서만 됩니다."); return CreateHardLinkW(Native.L(link), Native.L(target), IntPtr.Zero) ? null : new Win32Exception().Message; }
            if (kind == 3) { if (!dir) return I18n.T("정션은 폴더에만 만들 수 있습니다."); return Kit.Run("cmd.exe", "/d /c mklink /J \"" + link + "\" \"" + target + "\"", out var o, 15000, Encoding.Default) == 0 ? null : o.Trim(); }
            if (Native.CreateSymbolicLinkW(link, target, (dir ? 1u : 0u) | 2u) && Native.Exists(link)) return null; int e = Marshal.GetLastWin32Error();
            if (e == 1314) { Elevate("--fm-admin", "symlink", link, target); return Native.Exists(link) ? null : I18n.T("관리자 권한을 허용해야 합니다."); } return new Win32Exception(e).Message;
        }
        /// <summary>링크가 가리키는 곳</summary>
        public static string Target(string p) { try { if (p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return ShellLink.Target(p); using (var h = Native.CreateFileW(Native.L(p), 0, 7, IntPtr.Zero, 3, Native.FLAG_BACKUP, IntPtr.Zero)) { if (h.IsInvalid) return null; var b = new StringBuilder(2048); if (GetFinalPathNameByHandleW(h, b, b.Capacity, 0) == 0) return null; var s = b.ToString(); return s.StartsWith(@"\\?\UNC\") ? @"\\" + s.Substring(8) : s.StartsWith(@"\\?\") ? s.Substring(4) : s; } } catch { return null; } }

        /// <summary>관리자로 이 일만: MapNow.exe --fm-admin &lt;일&gt; … (UAC 한 번)</summary>
        public static bool Elevate(params string[] a) => Kit.RelaunchElevated(Kit.JoinArgs(a), true);
        public static int Admin(string[] a)
        {
            try
            {
                switch (a[1])
                {
                    case "symlink": return Native.CreateSymbolicLinkW(a[2], a[3], Native.IsDir(a[3]) ? 1u : 0u) ? 0 : 1;
                    case "own": case "reset": case "grant":
                    {
                        var log = new StringBuilder(); int rc = 0; string arg = a[2]; bool sub = a[3] == "1"; foreach (var p in File.ReadAllLines(a[4], Encoding.UTF8)) if (p.Length > 0) rc |= Perm(a[1], arg, sub, p, log); File.WriteAllText(a[4] + ".log", log.ToString(), Encoding.UTF8); return rc;
                    }
                }
            }
            catch (Exception ex) { Kit.Log("관리자 작업 실패: " + ex.Message); }
            return 1;
        }
        static int Perm(string op, string arg, bool sub, string p, StringBuilder log)
        {
            string q = "\"" + p.TrimEnd('\\') + (p.Length <= 3 ? "\\\\" : "") + "\"", t = sub ? " /T" : ""; bool dir = Native.IsDir(p); string o = ""; int rc;
            if (op == "own") { rc = Kit.Run("icacls.exe", q + " /setowner \"" + arg + "\"" + t + " /C /Q", out o, 1800000, Encoding.Default); if (rc != 0) { rc = Kit.Run("takeown.exe", "/F " + q + (sub && dir ? " /R /D Y" : ""), out var o2, 1800000, Encoding.Default); o += o2; } }
            else if (op == "reset") rc = Kit.Run("icacls.exe", q + " /reset" + t + " /C /Q", out o, 1800000, Encoding.Default);
            else rc = Kit.Run("icacls.exe", q + " /grant \"" + arg + "\"" + t + " /C /Q", out o, 1800000, Encoding.Default);
            log.AppendLine(p + ": " + (rc == 0 ? "OK" : o.Trim())); return rc;
        }
        /// <summary>권한 일: op = own · reset · grant ("사용자:(OI)(CI)F"). 결과 글</summary>
        public static string Permission(string op, string arg, bool sub, IEnumerable<string> paths)
        {
            string f = Path.Combine(Path.GetTempPath(), "mapnow-perm-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt"); File.WriteAllLines(f, paths, new UTF8Encoding(false));
            try { if (!Elevate("--fm-admin", op, arg, sub ? "1" : "0", f) || !File.Exists(f + ".log")) return I18n.T("관리자 권한을 허용해야 합니다."); return File.ReadAllText(f + ".log", Encoding.UTF8).Trim(); } finally { try { File.Delete(f); File.Delete(f + ".log"); } catch { } }
        }
        public static (string owner, List<(string who, string rights, bool inherited, bool deny)> list) Acl(string p)
        {
            FileSystemSecurity s = Directory.Exists(p) ? (FileSystemSecurity)Directory.GetAccessControl(p) : File.GetAccessControl(p); string N(IdentityReference i) { try { return i.Translate(typeof(NTAccount)).Value; } catch { return i.Value; } }
            var l = new List<(string, string, bool, bool)>(); foreach (FileSystemAccessRule r in s.GetAccessRules(true, true, typeof(SecurityIdentifier))) l.Add((N(r.IdentityReference), Rights(r.FileSystemRights), r.IsInherited, r.AccessControlType == AccessControlType.Deny)); string ow = ""; try { ow = N(s.GetOwner(typeof(SecurityIdentifier))); } catch { } return (ow, l);
        }
        static string Rights(FileSystemRights r) => (r & FileSystemRights.FullControl) == FileSystemRights.FullControl ? "모든 권한" : (r & FileSystemRights.Modify) == FileSystemRights.Modify ? "수정" : (r & FileSystemRights.Write) == FileSystemRights.Write && (r & FileSystemRights.Read) == FileSystemRights.Read ? "읽기 · 쓰기" : (r & FileSystemRights.ReadAndExecute) == FileSystemRights.ReadAndExecute ? "읽기 · 실행" : (r & FileSystemRights.Read) == FileSystemRights.Read ? "읽기" : "특수";

        /// <summary>속성 · 시간 바꾸기 (null = 그대로). 하위까지 가능. 실패 수</summary>
        public static int Set(IEnumerable<string> paths, uint on, uint off, DateTime? created, DateTime? written, DateTime? accessed, bool sub, List<string> errs)
        {
            int n = 0; void One(string p, bool top)
            {
                if (!Native.Stat(p, out var d)) return; bool dir = (d.Attr & Native.A_DIR) != 0;
                if (sub && dir && (d.Attr & Native.A_REPARSE) == 0) try { foreach (var c in Native.List(p).ToList()) One(p.TrimEnd('\\') + "\\" + c.Name, false); } catch (Exception ex) { errs.Add(ex.Message); }
                try
                {
                    uint a = ((d.Attr | on) & ~off) & 0x2027; if (((d.Attr & 0x2027) != a) && !Native.SetFileAttributesW(Native.L(p), a == 0 ? Native.A_NORMAL : a)) throw Native.Err(null, p);
                    if (created != null || written != null || accessed != null) using (var h = Native.CreateFileW(Native.L(p), Native.FILE_WRITE_ATTRIBUTES, 7, IntPtr.Zero, 3, Native.FLAG_BACKUP | Native.FLAG_OPEN_REPARSE, IntPtr.Zero)) { if (h.IsInvalid) throw Native.Err(null, p); if (!Native.SetBasic(h, created?.ToFileTime() ?? 0, accessed?.ToFileTime() ?? 0, written?.ToFileTime() ?? 0, 0)) throw Native.Err(null, p); }
                    n++;
                }
                catch (Exception ex) { errs.Add(ex.Message); }
            }
            foreach (var p in paths) One(p, true); return n;
        }
    }
}

// 디스크와 연결된 자리: /proc/self/mountinfo 와 /sys 에서 읽음 (다른 프로그램을 부르지 않아 늦지 않음). 연결 · 분리 · 꺼내기는 udisksctl / gio (관리자 권한 없이)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NowKit;

namespace MapNow
{
    public enum DiskKind { Unknown, Ssd, Hdd, Removable, Network }

    /// <summary>연결된 자리 하나</summary>
    public sealed class Mount
    {
        public string At, Fs, Source, Dev, Root, Options = ""; public bool ReadOnly, Pseudo, Network; public DiskKind Kind;
        /// <summary>대소문자를 가리지 않는 형식 (USB 의 FAT · exFAT, NTFS, 공유 폴더)</summary>
        public bool NoCase => Fs is "vfat" or "msdos" or "exfat" or "ntfs" or "ntfs3" or "fuseblk" or "hfsplus" or "cifs" or "smb3" or "9p"; public bool Fat => Fs is "vfat" or "msdos";
        public string Title { get { if (At == "/") return I18n.T("컴퓨터"); string n = Path.GetFileName(At); return n.Length > 0 ? n : At; } }
        public override string ToString() => At + " (" + Fs + ")";
    }

    public static class Disks
    {
        static readonly HashSet<string> Real = new() { "ext2", "ext3", "ext4", "xfs", "btrfs", "f2fs", "zfs", "bcachefs", "jfs", "reiserfs", "nilfs2", "vfat", "msdos", "exfat", "ntfs", "ntfs3", "fuseblk", "hfsplus", "hfs", "udf", "iso9660", "ubifs", "erofs" }, Net = new() { "nfs", "nfs4", "cifs", "smb3", "smbfs", "9p", "ceph", "glusterfs", "afs", "fuse.sshfs", "fuse.rclone", "fuse.gvfsd-fuse", "fuse.davfs", "davfs", "fuse.curlftpfs", "fuse.s3fs", "virtiofs", "drvfs" };
        static string Un(string s) { if (s.IndexOf('\\') < 0) return s; var b = new List<byte>(); var u = Encoding.UTF8.GetBytes(s); for (int i = 0; i < u.Length; i++) if (u[i] == '\\' && i + 3 < u.Length) { b.Add((byte)((u[i + 1] - 48) * 64 + (u[i + 2] - 48) * 8 + u[i + 3] - 48)); i += 3; } else b.Add(u[i]); return Encoding.UTF8.GetString(b.ToArray()); }
        /// <summary>시험용: mountinfo 대신 읽을 파일</summary>
        public static string Table = "/proc/self/mountinfo";
        public static List<Mount> All()
        {
            var r = new List<Mount>(); string[] t; try { t = File.ReadAllLines(Table); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return r; }
            foreach (var l in t)
            {
                var a = l.Split(' '); int d = Array.IndexOf(a, "-"); if (d < 6 || a.Length < d + 3) continue; var m = new Mount { Dev = a[2], Root = Un(a[3]), At = Un(a[4]), Options = a[5], ReadOnly = a[5].Split(',').Contains("ro"), Fs = a[d + 1], Source = Un(a[d + 2]) };
                m.Network = Net.Contains(m.Fs) || m.Fs.StartsWith("fuse.") && !Real.Contains(m.Fs); if (m.Network && m.Fs.StartsWith("fuse.") && !Net.Contains(m.Fs) && (m.At.StartsWith("/tmp/") || m.At.StartsWith("/run/") && !m.At.StartsWith("/run/media/") || Path.GetFileName(m.At).StartsWith("."))) { m.Network = false; m.Pseudo = true; r.RemoveAll(x => x.At == m.At); r.Add(m); continue; } m.Pseudo = !m.Network && !Real.Contains(m.Fs) && m.Fs is not ("tmpfs" or "overlay" or "ramfs"); r.RemoveAll(x => x.At == m.At); r.Add(m);   // 같은 자리에 겹쳐 연결하면 나중 것이 보임
            }
            return r;
        }
        static readonly Dictionary<string, (bool? rota, bool rem)> _q = new();
        static (bool? rota, bool rem) Queue(string dev)
        {
            lock (_q) if (_q.TryGetValue(dev, out var v)) return v; (bool?, bool) r = (null, false); try
            {
                string d = "/sys/dev/block/" + dev; if (Directory.Exists(d)) { d = new DirectoryInfo(d).ResolveLinkTarget(true)?.FullName ?? d; for (string p = d; p != null && p.StartsWith("/sys/"); p = Path.GetDirectoryName(p)) if (File.Exists(p + "/queue/rotational")) { bool usb = d.Contains("/usb") || d.Contains("/mmc_host/"); r = (File.ReadAllText(p + "/queue/rotational").Trim() == "1", File.Exists(p + "/removable") && File.ReadAllText(p + "/removable").Trim() == "1" || usb); break; } }
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            lock (_q) return _q[dev] = r;
        }
        static string DevOf(Mount m) { if (!m.Dev.StartsWith("0:") || !m.Source.StartsWith("/dev/")) return m.Dev; try { string s = File.ResolveLinkTarget(m.Source, true)?.FullName ?? m.Source; return File.ReadAllText("/sys/class/block/" + Path.GetFileName(s) + "/dev").Trim(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return m.Dev; } }   // btrfs 는 번호가 0:n
        /// <summary>이 경로가 있는 디스크 (아직 없는 경로면 있는 데까지)</summary>
        public static Mount Of(string path, List<Mount> all = null)
        {
            path = Real_(path); Mount best = null; foreach (var m in all ?? All()) if ((path == m.At || m.At == "/" || path.StartsWith(m.At + "/", StringComparison.Ordinal)) && (best == null || m.At.Length >= best.At.Length)) best = m; if (best == null) return new Mount { At = "/", Fs = "", Dev = "", Root = "/", Source = "" };
            if (best.Kind == DiskKind.Unknown) best.Kind = KindOf(best); return best;
        }
        public static DiskKind KindOf(Mount m) { if (m.Network) return DiskKind.Network; var (rota, rem) = Queue(DevOf(m)); return rem ? DiskKind.Removable : rota == null ? m.Fs == "tmpfs" ? DiskKind.Ssd : DiskKind.Unknown : rota.Value ? DiskKind.Hdd : DiskKind.Ssd; }
        /// <summary>링크를 모두 따라간 진짜 경로 (없는 뒤쪽은 그대로 붙임)</summary>
        public static string Real_(string path)
        {
            path = Nix.NoSlash(Path.GetFullPath(path)); string rest = ""; string p = path; while (Nix.Stat(p, true) == null) { string up = Path.GetDirectoryName(p); if (up == null) return path; rest = "/" + Path.GetFileName(p) + rest; p = up; }
            return Nix.NoSlash(Nix.RealPath(p) ?? p) is var r && rest.Length == 0 ? r : (r == "/" ? "" : r) + rest;
        }
        public static long Free(string path) { try { while (!Directory.Exists(path)) path = Path.GetDirectoryName(path); return new DriveInfo(path).AvailableFreeSpace; } catch (Exception) { return -1; } }
        public static (long free, long total) Space(string path) { try { var d = new DriveInfo(path); return (d.AvailableFreeSpace, d.TotalSize); } catch (Exception) { return (-1, -1); } }

        /// <summary>왼쪽 막대에 보일 디스크: 내 디스크 · USB · 네트워크 (시스템이 쓰는 작은 자리는 뺌)</summary>
        public static List<Mount> Shown()
        {
            var r = new List<Mount>(); var seen = new HashSet<string>(); foreach (var m in All().OrderBy(m => m.At.Length))
            {
                if (m.Pseudo || m.Fs is "tmpfs" or "ramfs" or "overlay" && m.At != "/" || m.Fs == "fuse.gvfsd-fuse" || m.Fs is "erofs" && m.At != "/") continue; if (m.At != "/" && (m.At.StartsWith("/boot") || m.At.StartsWith("/snap") || m.At.StartsWith("/var/") || m.At.StartsWith("/usr") || m.At.StartsWith("/etc") || m.At.StartsWith("/proc") || m.At.StartsWith("/sys") || m.At.StartsWith("/run/") && !m.At.StartsWith("/run/media/") || m.At == "/home" && !seen.Add("home"))) continue;
                if (File.Exists(m.At) || !seen.Add(m.Dev + "|" + m.Root)) continue; m.Kind = KindOf(m); r.Add(m);
            }
            return r;
        }

        // ── 아직 연결하지 않은 디스크 ──
        public sealed class Block { public string Dev, Label, Fs; public long Size; public override string ToString() => (Label.Length > 0 ? Label : Path.GetFileName(Dev)) + " · " + Kit.Size(Size); }
        public static bool CanMount => Kit.Which("udisksctl") != null;
        /// <summary>연결할 수 있는데 아직 안 된 디스크 (lsblk). 시스템이 쓰는 것 · 스왑 · 잠긴 것은 뺌</summary>
        public static List<Block> Unmounted()
        {
            var r = new List<Block>(); if (!CanMount || Kit.Which("lsblk") == null) return r; if (Kit.Run("lsblk", new[] { "-J", "-b", "-o", "PATH,LABEL,FSTYPE,SIZE,MOUNTPOINT,TYPE,HOTPLUG,PARTTYPENAME" }, out var o, 4000) != 0) return r;
            void Walk(List<object> l) { foreach (var x in l ?? new List<object>()) { string fs = MiniJson.Str(x, "fstype") ?? "", mp = MiniJson.Str(x, "mountpoint") ?? "", pt = MiniJson.Str(x, "parttypename") ?? "", dev = MiniJson.Str(x, "path") ?? ""; if (Real.Contains(fs == "ntfs" ? "ntfs" : fs) && mp.Length == 0 && !dev.StartsWith("/dev/loop") && !pt.Contains("EFI") && !pt.Contains("recovery") && !pt.Contains("BIOS")) r.Add(new Block { Dev = dev, Label = MiniJson.Str(x, "label") ?? "", Fs = fs, Size = (long)MiniJson.Num(x, 0, "size") }); Walk(MiniJson.Arr(MiniJson.Get(x, "children"))); } }
            try { Walk(MiniJson.Arr(MiniJson.Get(MiniJson.Parse(o), "blockdevices"))); } catch (Exception ex) { Kit.Log("lsblk: " + ex.Message); } return r;
        }
        /// <summary>연결하고 자리를 돌려줌</summary>
        public static string MountIt(Block b)
        {
            int c = Kit.Run("udisksctl", new[] { "mount", "-b", b.Dev }, out var o, 60000); if (c != 0) throw new IOException(Tidy(o)); foreach (var m in All()) if (m.Source == b.Dev) return m.At; int i = o.IndexOf(" at "); return i > 0 ? o.Substring(i + 4).Trim().TrimEnd('.') : null;
        }
        static string Tidy(string o) { o = o.Trim(); int i = o.LastIndexOf(": "); if (o.Contains("NotAuthorized")) return "권한이 없습니다"; if (o.Contains("DeviceBusy") || o.Contains("busy")) return "다른 프로그램이 이 디스크를 쓰고 있습니다. 열어 둔 파일과 창을 닫고 다시 해 보세요."; return i > 0 && i + 2 < o.Length ? o.Substring(i + 2) : o; }
        /// <summary>쓰던 것을 모두 디스크에 적고 연결을 끊은 뒤, USB 면 전원까지 끔. 이 앱의 작업이 쓰는 중이면 하지 않음</summary>
        public static void Eject(Mount m)
        {
            if (m.At == "/" || !m.Source.StartsWith("/dev/")) throw new IOException("이 디스크는 꺼낼 수 없습니다"); if (Jobs.Uses(m.At)) throw new IOException("이 디스크를 쓰는 작업이 끝나지 않았습니다."); if (!CanMount) throw new IOException("udisks2 가 없어 꺼낼 수 없습니다. 파일 관리자에서 꺼내 주세요.");
            if (Kit.Run("udisksctl", new[] { "unmount", "-b", m.Source }, out var o, 120000) != 0) throw new IOException(Tidy(o)); if (KindOf(m) == DiskKind.Removable) { string d = Whole(m.Source); if (!All().Any(x => x.Source.StartsWith(d))) Kit.Run("udisksctl", new[] { "power-off", "-b", d }, out _, 30000); }
        }
        static string Whole(string dev) { try { string n = Path.GetFileName(dev), p = new DirectoryInfo("/sys/class/block/" + n).ResolveLinkTarget(true)?.FullName; if (p != null && File.Exists(p + "/partition")) return "/dev/" + Path.GetFileName(Path.GetDirectoryName(p)); } catch (IOException) { } return dev; }
    }
}

// 파일 다루기: 지우기 · 이름 바꾸기 · 새로 만들기 · 링크 · 권한. 화면과 명령줄이 함께 씀
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NowKit;

namespace MapNow
{
    public static class Ops
    {
        /// <summary>쓸 수 없는 이름이면 까닭</summary>
        public static string Bad(string n) => n.Length == 0 ? "이름을 입력하세요" : n is "." or ".." ? "쓸 수 없는 이름입니다" : n.Contains('/') || n.Contains('\0') ? "이름에 / 는 쓸 수 없습니다" : Encoding.UTF8.GetByteCount(n) > 255 ? "이름이 너무 깁니다" : null;

        /// <summary>휴지통으로(forever = false) 또는 완전히. 하나가 안 되어도 나머지는 하고, 못 한 것은 그 자리에 그대로</summary>
        public static Job Delete(IList<string> paths, bool forever, Action<Job> done = null)
        {
            var l = Engine.Tops(paths.Select(p => Nix.NoSlash(Path.GetFullPath(p))).Distinct().ToList()); return Jobs.Add(new JobSpec { Title = I18n.F(forever ? "완전히 지우기 · {0}" : "휴지통으로 · {0}", l.Count == 1 ? Path.GetFileName(l[0]) : I18n.F("{0}개", l.Count)), Sources = l, Runner = j =>
            {
                j.TotalFiles = l.Count; var sent = new List<(string, string)>(); int gone = 0; try
                {
                    foreach (var p in l)
                    {
                        j.Wait(); j.Current = p; try { if (Nix.Stat(p) == null) throw new FileNotFoundException(p); if (forever) { Engine.DeleteTree(p, j.Cts.Token, x => { j.Wait(); j.Current = x; }); gone++; } else foreach (var e in Bin.Recycle(new[] { p }, sent)) lock (j.Failed) j.Failed.Add(new FileItem { Src = p, Error = e.StartsWith(p + ": ") ? e.Substring(p.Length + 2) : e }); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { lock (j.Failed) j.Failed.Add(new FileItem { Src = p, Error = I18n.T(Nix.Say(ex)) }); if (forever) gone++; } j.DoneFiles++;
                    }
                }
                finally { UndoLog.Trashed(sent); if (gone > 0) UndoLog.Block(I18n.T("완전히 지우기")); }
            } }, null, null, done);
        }
        /// <summary>휴지통에 든 것(휴지통 안의 자리)을 완전히 지움</summary>
        public static Job Purge(IList<string> inBin, Action<Job> done = null) => Jobs.Add(new JobSpec { Title = I18n.F("휴지통에서 지우기 · {0}", I18n.F("{0}개", inBin.Count)), Sources = inBin.ToList(), Runner = j => { j.TotalFiles = inBin.Count; foreach (var p in inBin) { j.Wait(); j.Current = p; try { Engine.DeleteTree(p, j.Cts.Token); Bin.Forget(p); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { lock (j.Failed) j.Failed.Add(new FileItem { Src = p, Error = I18n.T(Nix.Say(ex)) }); } j.DoneFiles++; } } }, null, null, done);

        public static string Mkdir(string dir, string name) { if (Bad(name) is { } b) throw new IOException(b); string p = Path.Combine(dir, name); if (!Sys.Mkdir(p, 0x1FF)) throw new IOException(I18n.F("이미 있음: {0}", name)); UndoLog.Made(p); return p; }
        public static string NewFile(string dir, string name) { if (Bad(name) is { } b) throw new IOException(b); string p = Path.Combine(dir, name); if (Nix.Stat(p) != null) throw new IOException(I18n.F("이미 있음: {0}", name)); Sys.close(Sys.Create(p)); Sys.TryChmod(p, 0x1B6 & ~Nix.Umask); UndoLog.Made(p); return p; }
        public static string Rename(string p, string name) { var e = new List<string>(); RenameMany(new() { (p, name) }, e); if (e.Count > 0) throw new IOException(e[0]); return Path.Combine(Path.GetDirectoryName(p), name); }

        /// <summary>여러 이름 바꾸기 (경로, 새 이름). 서로 맞물린 것도 되고, 자리가 차 있으면 그것만 빼고 알려 줌. 임시 이름은 서로 도는 것 하나에만 잠깐</summary>
        public static List<(string from, string to)> RenameMany(List<(string path, string name)> l, List<string> err)
        {
            var todo = new List<(string from, string to)>(); foreach (var (p, n) in l) { string to = Path.Combine(Path.GetDirectoryName(p), n); if (to == p) continue; if (Bad(n) is { } b) err.Add(Path.GetFileName(p) + ": " + I18n.T(b)); else todo.Add((p, to)); }
            foreach (var g in todo.GroupBy(x => x.to).Where(g => g.Count() > 1).ToList()) foreach (var x in g.Skip(1)) { err.Add(I18n.F("{0}: 같은 이름이 둘이 됩니다 ({1})", Path.GetFileName(x.from), Path.GetFileName(x.to))); todo.Remove(x); }
            var done = new List<(string, string)>(); void Ren(string a, string b, string shown) { try { if (!Nix.RenameNew(a, b) && !(Engine.SameId(a, b) && Nix.Stat(a)?.Links <= 1 | Nix.Stat(a) is { IsDir: true } && Force(a, b))) throw new IOException("같은 이름이 이미 있습니다"); done.Add((shown, b)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { err.Add(Path.GetFileName(shown) + ": " + I18n.T(Nix.Say(ex))); if (a != shown) try { Nix.RenameNew(a, shown); } catch (Exception) { err.Add(a); } } }
            while (todo.Count > 0)
            {
                var from = todo.Select(x => x.from).ToHashSet(); var free = todo.Where(x => !from.Contains(x.to)).ToList(); if (free.Count > 0) { foreach (var x in free) { todo.Remove(x); Ren(x.from, x.to, x.from); } continue; }
                var c = todo[0]; todo.RemoveAt(0); string tmp = Path.Combine(Path.GetDirectoryName(c.from), "." + Guid.NewGuid().ToString("N").Substring(0, 8) + Engine.Tail); try { Nix.Rename(c.from, tmp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { err.Add(Path.GetFileName(c.from) + ": " + I18n.T(Nix.Say(ex))); continue; }
                string need = c.from; while (todo.FindIndex(x => x.to == need) is >= 0 and var i) { var x = todo[i]; todo.RemoveAt(i); Ren(x.from, x.to, x.from); need = x.from; } Ren(tmp, c.to, c.from);   // 돌던 고리를 뒤에서부터 채우고 마지막에 처음 것
            }
            UndoLog.Renamed(done); return done;
        }
        static bool Force(string a, string b) { Nix.Rename(a, b); return true; }

        /// <summary>여러 이름의 새 이름 만들기. {n} 차례 · {name} 이름 · {ext} 확장자</summary>
        public static List<string> NewNames(IList<string> names, string find, string with, bool regex, int cas, string pattern, int start, int digits)
        {
            Regex r = null; if (find.Length > 0) r = new Regex(regex ? find : Regex.Escape(find), regex ? 0 : RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)); var o = new List<string>(); int k = start; foreach (var n in names)
            {
                int dot = n.LastIndexOf('.'); if (dot <= 0) dot = n.Length; string a = n.Substring(0, dot), e = n.Substring(dot); if (r != null) a = regex ? r.Replace(a, with) : r.Replace(a, _ => with); if (cas == 1) a = a.ToLowerInvariant(); else if (cas == 2) a = a.ToUpperInvariant(); if (pattern.Length > 0) a = pattern.Replace("{name}", a).Replace("{n}", k.ToString("D" + Math.Max(1, digits))).Replace("{ext}", e.TrimStart('.')); k++; o.Add(a + e);
            }
            return o;
        }

        public static string LinkTo(string target, string at, bool hard) { if (Nix.Stat(at) != null) at = Engine.Unique(at); if (hard) Sys.HardLink(target, at); else Sys.Symlink(at, target); UndoLog.Made(at); return at; }
        /// <summary>권한 바꾸기. set 의 비트를 켜고 clear 의 비트를 끔. 폴더 안까지면, 파일에는 '실행' 을 새로 켜지 않음 (이미 실행 파일인 것은 빼고)</summary>
        public static List<string> Chmod(IEnumerable<string> l, uint set, uint clear, bool deep)
        {
            var bad = new List<string>(); void One(string p, bool top) { if (Nix.Stat(p) is not { } s || s.IsLink) return; uint on = set; if (!top && !s.IsDir && (s.Mode & 0x49) == 0) on &= ~0x49u; uint m = s.Mode & 0xFFF & ~clear | on; try { if (m != (s.Mode & 0xFFF)) Sys.Chmod(p, m); if (deep && s.IsDir) foreach (var n in Sys.Names(p)) One(p + "/" + n, false); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { bad.Add(p + ": " + I18n.T(Nix.Say(ex))); } }
            foreach (var p in l) One(p, true); return bad;
        }
        public static string ModeText(uint m) { const string k = "rwxrwxrwx"; var c = new char[9]; for (int i = 0; i < 9; i++) c[i] = (m >> (8 - i) & 1) != 0 ? k[i] : '-'; if ((m & 0x800) != 0) c[2] = c[2] == 'x' ? 's' : 'S'; if ((m & 0x400) != 0) c[5] = c[5] == 'x' ? 's' : 'S'; if ((m & 0x200) != 0) c[8] = c[8] == 'x' ? 't' : 'T'; return new string(c); }
        static Dictionary<uint, string> _users, _groups; static Dictionary<uint, string> Read(string f) { var r = new Dictionary<uint, string>(); try { foreach (var l in File.ReadLines(f)) { var a = l.Split(':'); if (a.Length > 2 && uint.TryParse(a[2], out var id)) r.TryAdd(id, a[0]); } } catch (IOException) { } return r; }
        public static string User(uint id) => (_users ??= Read("/etc/passwd")).TryGetValue(id, out var n) ? n : id.ToString(); public static string Group(uint id) => (_groups ??= Read("/etc/group")).TryGetValue(id, out var n) ? n : id.ToString();
        /// <summary>폴더 안의 크기 (링크는 따라가지 않고, 이어진 파일은 한 번만)</summary>
        public static (long bytes, long files, long dirs, long unread) Measure(IEnumerable<string> l, CancellationToken ct, Action<long, long> step = null)
        {
            long b = 0, f = 0, d = 0, u = 0; var seen = new HashSet<(long, ulong)>(); var st = new Stack<string>(l); int k = 0; while (st.Count > 0) { ct.ThrowIfCancellationRequested(); string p = st.Pop(); if (Nix.Stat(p) is not { } s) continue; if (s.IsDir) { d++; try { foreach (var n in Sys.Names(p)) st.Push(p + "/" + n); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { u++; } } else { f++; if (s.Links < 2 || seen.Add((s.Dev, s.Ino))) b += s.Size; } if ((++k & 1023) == 0) step?.Invoke(b, f); } return (b, f, d, u);
        }
        public static string HashFile(string p, string kind, CancellationToken ct, Action<double> step = null)
        {
            using var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1); using var h = System.Security.Cryptography.IncrementalHash.CreateHash(kind switch { "md5" => System.Security.Cryptography.HashAlgorithmName.MD5, "sha1" => System.Security.Cryptography.HashAlgorithmName.SHA1, "sha512" => System.Security.Cryptography.HashAlgorithmName.SHA512, _ => System.Security.Cryptography.HashAlgorithmName.SHA256 }); var b = new byte[1 << 20]; long at = 0; int n; while ((n = f.Read(b)) > 0) { ct.ThrowIfCancellationRequested(); h.AppendData(b, 0, n); at += n; step?.Invoke(f.Length > 0 ? (double)at / f.Length : 1); } return Convert.ToHexString(h.GetHashAndReset()).ToLowerInvariant();
        }
    }
}

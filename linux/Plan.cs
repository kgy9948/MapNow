// 먼저 보기: 옮기기 전에 양쪽을 훑어 겹치는 이름과 할 일을 정함 (아무것도 바꾸지 않음). 자주 쓰는 짝
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NowKit;

namespace MapNow
{
    public enum ClashKind { Same, Newer, Older, Different, Blocked }
    /// <summary>이름이 겹치는 파일 하나: 계획할 때 본 양쪽의 모습과 할 일 (시간은 나노초)</summary>
    public sealed class Clash { public string Src, Dst; public long SrcSize, DstSize, SrcTime, DstTime; public ClashKind Kind; public ConflictChoice Do; }

    public sealed class MovePlan
    {
        public JobSpec Spec; public long Files, Folders, Bytes, Free = -1; public bool Rename; public readonly List<Clash> Clashes = new(); public readonly List<string> Stops = new(), Notes = new();
        public long Need => Rename ? 0 : Math.Max(0, Bytes - Clashes.Where(c => c.Do == ConflictChoice.Skip).Sum(c => c.SrcSize));
        public static ConflictChoice Default(ClashKind k) => k switch { ClashKind.Newer => ConflictChoice.Overwrite, ClashKind.Different => ConflictChoice.Rename, _ => ConflictChoice.Skip };
        public static MovePlan Make(JobSpec s, Action<string, long> prog, CancellationToken ct)
        {
            var p = new MovePlan { Spec = s }; string dest = Nix.NoSlash(Path.GetFullPath(s.Dest)); var m = Disks.Of(dest); p.Free = Disks.Free(dest); var no = Engine.Not(s.Exclude); var srcs = s.Sources.Select(x => Nix.NoSlash(Path.GetFullPath(x))).Distinct().ToList(); if (s.Op == OpKind.Move) srcs = Engine.Tops(srcs);
            var dd = Nix.Stat(dest, true); p.Rename = s.Op == OpKind.Move && dd is { } d0 && srcs.All(x => Nix.Stat(x)?.Dev == d0.Dev); if (srcs.Select(Path.GetFileName).Distinct(m.NoCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).Count() < srcs.Count) p.Notes.Add(I18n.T("이름이 같은 원본이 여럿 있습니다. 하나만 그 이름을 쓰고 나머지는 '이름 (2)' 처럼 둘 다 남깁니다."));
            void One(string a, string b, St x)
            {
                p.Files++; if (x.IsReg) p.Bytes += x.Size; if (m.Fat && x.Size > 0xFFFFFFFFL && !p.Rename) p.Stops.Add(I18n.F("FAT32 에는 4 GB 넘는 파일을 담을 수 없음: {0}", a)); if ((p.Files & 255) == 0) prog?.Invoke(a, p.Files); if (Nix.Stat(b) is not { } y) return;
                var c = new Clash { Src = a, Dst = b, SrcSize = x.Size, DstSize = y.Size, SrcTime = x.Mns, DstTime = y.Mns }; long dt = x.Mns - y.Mns; bool near = Math.Abs(dt) <= 2_000_000_000; c.Kind = y.IsDir ? ClashKind.Blocked : near ? x.Size == y.Size ? ClashKind.Same : ClashKind.Different : dt > 0 ? ClashKind.Newer : ClashKind.Older; c.Do = Default(c.Kind); p.Clashes.Add(c);
            }
            foreach (var x in srcs)
            {
                ct.ThrowIfCancellationRequested(); if (Nix.Stat(x) is not { } a) { p.Stops.Add(I18n.F("찾을 수 없음: {0}", x)); continue; } if (a.IsDir && Engine.Inside(dest, x)) { p.Stops.Add(I18n.F("폴더를 그 안으로 복사 · 이동할 수 없습니다: {0}", x)); continue; }
                if (dd is { } d1 && Nix.Stat(Path.GetDirectoryName(x), true) is { } u && u.Ino == d1.Ino && u.Dev == d1.Dev) { if (s.Op == OpKind.Move) { p.Stops.Add(I18n.F("이미 그 폴더에 있음: {0}", x)); continue; } p.Notes.Add(I18n.F("같은 폴더라 새 이름으로 복사본을 만듦: {0}", Path.GetFileName(x))); if (!a.IsDir) { p.Files++; p.Bytes += a.Size; } continue; }
                string to = Path.Combine(dest, Path.GetFileName(x)); if (!a.IsDir) { One(x, to, a); continue; } var st = new Stack<(string, string)>(); st.Push((x, to)); p.Folders++;
                while (st.Count > 0)
                {
                    ct.ThrowIfCancellationRequested(); var (sd, td) = st.Pop(); List<string> l; try { l = Sys.Names(sd); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { p.Stops.Add(I18n.F("읽지 못함: {0}", sd)); continue; } if (Nix.Stat(td) is { IsDir: false }) p.Stops.Add(I18n.F("같은 이름의 파일이 있어 폴더를 만들 수 없음: {0}", td));
                    foreach (var n in l) { if (no(n) || Nix.Stat(sd + "/" + n) is not { } y) continue; if (y.IsDir) { p.Folders++; st.Push((sd + "/" + n, td + "/" + n)); } else One(sd + "/" + n, td + "/" + n, y); }
                }
            }
            return p;
        }
        /// <summary>정한 대로 옮길 작업: 본 뒤에 달라진 자리는 묻지 않고 둘 다 남김</summary>
        public JobSpec Go() { var s = Spec.Clone(); s.Plan = Clashes.ToDictionary(c => c.Dst); return s; }
    }

    /// <summary>자주 쓰는 짝 (원본 폴더 → 대상 폴더)</summary>
    public sealed class Pair
    {
        public string Name = "", Src = "", Dest = ""; public bool Move, Mirror;
        static string F => Path.Combine(Kit.DataDir, "pairs.json");
        public static List<Pair> Load() { try { if (File.Exists(F)) return (MiniJson.Arr(MiniJson.Parse(File.ReadAllText(F))) ?? new List<object>()).Select(o => new Pair { Name = MiniJson.Str(o, "name") ?? "", Src = MiniJson.Str(o, "src") ?? "", Dest = MiniJson.Str(o, "dest") ?? "", Move = MiniJson.Get(o, "move") is true, Mirror = MiniJson.Get(o, "mirror") is true }).ToList(); } catch (Exception ex) { Kit.Log("pairs.json: " + ex.Message); } return new(); }
        public static void Save(List<Pair> l) => Kit.WritePrivate(F, MiniJson.Write(l.Select(p => (object)MiniJson.O("name", p.Name, "src", p.Src, "dest", p.Dest, "move", p.Move, "mirror", p.Mirror)).ToList()), true);
        /// <summary>폴더 안의 것을 대상으로 (폴더 자신이 아니라)</summary>
        public JobSpec Spec() { if (!Directory.Exists(Src)) throw new IOException(I18n.F("원본 폴더가 지금 없습니다: {0}", Src)); if (!Directory.Exists(Dest)) throw new IOException(I18n.F("대상 폴더가 지금 없습니다: {0}", Dest)); return new JobSpec { Op = Move ? OpKind.Move : OpKind.Copy, Dest = Dest, Sources = Sys.Names(Src).Select(n => Path.Combine(Src, n)).ToList(), Conflict = Conflict.Changed, Title = Name }; }
    }
}

// 찾기에서 연 횟수 · 마지막으로 연 때 · 찾은 말 기록 · 거르개 · 즐겨 찾는 말 (find.json). 모두 이 PC 에만
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NowKit;

namespace MapNow.Find
{
    public sealed class RunLog : IRunInfo
    {
        public sealed class Filter { public string Name = "", Query = "", Macro = "", Icon = ""; public bool Own; }
        public sealed class Mark { public string Name = "", Query = "", Filter = "", Sort = "name"; public bool Desc; public int Opt; }
        public static readonly RunLog I = new RunLog(); static bool _loaded, _dirty; static readonly Dictionary<string, (int count, DateTime last)> _r = new Dictionary<string, (int, DateTime)>(StringComparer.OrdinalIgnoreCase); public static List<string> History = new List<string>(); public static List<Filter> Own = new List<Filter>(); public static List<Mark> Marks = new List<Mark>();
        static string F => Path.Combine(Kit.DataDir, "find.json");
        public static bool Keep { get => Kit.GetBool("find.history", true); set { Kit.Set("find.history", value); if (!value) { History.Clear(); _r.Clear(); _dirty = true; Save(); } } }
        public static void Load()
        {
            if (_loaded) return; _loaded = true; Query.Macro = n => { var f = Own.FirstOrDefault(x => string.Equals(x.Macro, n, StringComparison.OrdinalIgnoreCase) && x.Macro.Length > 0) ?? Own.FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase)); return f?.Query; }; try
            {
                if (!File.Exists(F)) return; var j = MiniJson.Parse(File.ReadAllText(F, Encoding.UTF8)); foreach (var o in MiniJson.Arr(MiniJson.Get(j, "runs")) ?? new List<object>()) _r[MiniJson.Str(o, "p") ?? ""] = ((int)MiniJson.Num(o, 1, "n"), new DateTime((long)(MiniJson.Num(o, 0, "t") * 1e7), DateTimeKind.Local)); History = (MiniJson.Arr(MiniJson.Get(j, "history")) ?? new List<object>()).OfType<string>().ToList();
                Own = (MiniJson.Arr(MiniJson.Get(j, "filters")) ?? new List<object>()).Select(o => new Filter { Name = MiniJson.Str(o, "name") ?? "", Query = MiniJson.Str(o, "query") ?? "", Macro = MiniJson.Str(o, "macro") ?? "", Own = true }).ToList(); Marks = (MiniJson.Arr(MiniJson.Get(j, "marks")) ?? new List<object>()).Select(o => new Mark { Name = MiniJson.Str(o, "name") ?? "", Query = MiniJson.Str(o, "query") ?? "", Filter = MiniJson.Str(o, "filter") ?? "", Sort = MiniJson.Str(o, "sort") ?? "name", Desc = MiniJson.Bool(o, false, "desc"), Opt = (int)MiniJson.Num(o, 0, "opt") }).ToList();
            }
            catch (Exception ex) { Kit.Log("find.json: " + ex.Message); }
        }
        public static void Changed() { _dirty = true; Save(); }
        public static void Save()
        {
            if (!_dirty || DevShot.On) return; _dirty = false; try { File.WriteAllText(F, MiniJson.Write(MiniJson.O("runs", _r.OrderByDescending(x => x.Value.last).Take(5000).Select(x => (object)MiniJson.O("p", x.Key, "n", (double)x.Value.count, "t", Math.Floor(x.Value.last.Ticks / 1e7))).ToList(), "history", History.Take(200).Cast<object>().ToList(), "filters", Own.Select(f => (object)MiniJson.O("name", f.Name, "query", f.Query, "macro", f.Macro)).ToList(), "marks", Marks.Select(m => (object)MiniJson.O("name", m.Name, "query", m.Query, "filter", m.Filter, "sort", m.Sort, "desc", m.Desc, "opt", (double)m.Opt)).ToList())), new UTF8Encoding(false)); } catch (Exception ex) { Kit.Log("find.json: " + ex.Message); }
        }
        IEnumerable<KeyValuePair<string, (int count, DateTime last)>> IRunInfo.Runs { get { lock (_r) return _r.ToList(); } }
        public static int Count(string p) { lock (_r) return _r.TryGetValue(p, out var x) ? x.count : 0; }
        public static double Weight(string p) { lock (_r) return !_r.TryGetValue(p, out var x) ? 0 : Math.Min(60, 12 * Math.Log(1 + x.count, 2) + (DateTime.Now - x.last < TimeSpan.FromDays(7) ? 14 : 0)); }
        public static void Ran(string p) { if (!Keep) return; lock (_r) { _r.TryGetValue(p, out var x); _r[p] = (x.count + 1, DateTime.Now); } _dirty = true; }
        public static void SetCount(string p, int n) { lock (_r) { if (n <= 0) _r.Remove(p); else _r[p] = (n, DateTime.Now); } Changed(); }
        public static void Said(string q) { q = q.Trim(); if (!Keep || q.Length == 0) return; History.RemoveAll(x => string.Equals(x, q, StringComparison.OrdinalIgnoreCase)); History.Insert(0, q); if (History.Count > 200) History.RemoveAt(200); _dirty = true; }

        public static readonly Filter[] Std = { new Filter { Name = "모두" }, new Filter { Name = "폴더", Query = "folder:", Icon = "\uED25" }, new Filter { Name = "문서", Query = "doc:", Icon = "\uE8A5" }, new Filter { Name = "그림", Query = "pic:", Icon = "\uE91B" }, new Filter { Name = "영상", Query = "video:", Icon = "\uE714" }, new Filter { Name = "소리", Query = "audio:", Icon = "\uE8D6" }, new Filter { Name = "압축", Query = "zip:", Icon = "\uE7B8" }, new Filter { Name = "실행 파일", Query = "exe:", Icon = "\uE756" } };
        public static List<Filter> Filters => Std.Concat(Own).ToList();
    }

#if !LINUX
    /// <summary>목록 파일 (.efu · csv · txt)</summary>
    public static class ListFile
    {
        /// <summary>EFU 를 읽어 따로 된 색인으로 (드라이브가 없어도 볼 수 있음)</summary>
        public static Index Open(string file)
        {
            var x = new Index(); var rows = Csv(File.ReadAllText(file, Encoding.UTF8)); if (rows.Count == 0) throw new InvalidDataException(I18n.T("빈 목록 파일입니다.")); var head = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList(); int fn = head.LastIndexOf("filename"); if (fn < 0) throw new InvalidDataException(I18n.T("목록 파일이 아닙니다 (Filename 열이 없음).")); int sz = head.LastIndexOf("size"), dm = head.LastIndexOf("date modified"), dc = head.LastIndexOf("date created"), at = head.LastIndexOf("attributes"); string dir = Path.GetDirectoryName(Path.GetFullPath(file));
            string G(List<string> r, int i) => i >= 0 && i < r.Count ? r[i].Trim() : ""; long Ft(string s) { if (s.Length == 0) return 0; if (long.TryParse(s, out var n)) return n; return DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var d) ? d.ToFileTime() : 0; }
            var map = new Dictionary<string, (bool d, uint a, long s, long m, long c)>(StringComparer.OrdinalIgnoreCase); foreach (var r in rows.Skip(1)) { var p = G(r, fn).Replace('/', '\\'); if (p.Length == 0) continue; bool d = p.EndsWith("\\"); p = p.TrimEnd('\\'); if (!(p.Length > 1 && p[1] == ':') && !p.StartsWith("\\\\")) { try { p = Path.GetFullPath(p.StartsWith("\\") ? dir + p : Path.Combine(dir, p)).TrimEnd('\\'); } catch { continue; } } var a = G(r, at); uint av = 0; if (a.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) uint.TryParse(a.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out av); else uint.TryParse(a, out av); long.TryParse(G(r, sz), out var s); map[p] = (d || (av & 0x10) != 0, av, s, Ft(G(r, dm)), Ft(G(r, dc))); }
            // 나무로: 부모 폴더가 목록에 없으면 이름만 채워 넣음
            var kids = new Dictionary<string, List<Index.Item>>(StringComparer.OrdinalIgnoreCase); var made = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var roots = new List<string>(); string Root(string p) { if (!p.StartsWith("\\\\")) return p.Substring(0, 2); var q = p.Split('\\'); return q.Length >= 4 ? "\\\\" + q[2] + "\\" + q[3] : p; }
            void Put(string p, bool d, uint a, long s, long m, long c) { var rt = Root(p); if (p.Length <= rt.Length) { if (made.Add(rt)) roots.Add(rt); return; } if (!made.Add(p)) return; string par = p.Substring(0, p.LastIndexOf('\\')); if (!made.Contains(par)) { if (map.TryGetValue(par, out var z)) Put(par, true, z.a, 0, z.m, z.c); else Put(par, true, 0x10, 0, 0, 0); } if (!kids.TryGetValue(par, out var l)) kids[par] = l = new List<Index.Item>(); l.Add(new Index.Item { Name = p.Substring(p.LastIndexOf('\\') + 1), Dir = d, Attr = a & ~0x400u, Size = s, Written = m, Created = c }); }
            foreach (var k in map) Put(k.Key, k.Value.d, k.Value.a, k.Value.s, k.Value.m, k.Value.c); var none = new int[0].ToLookup(i => i); foreach (var rt in roots) { var v = x.AddVol(rt); var st = new Stack<(int e, string p)>(); st.Push((v.Root, rt)); while (st.Count > 0) { var (e, p) = st.Pop(); if (!kids.TryGetValue(p, out var l)) continue; foreach (var n in x.SyncDir(v, e, l, none)) st.Push((n.e, p + "\\" + n.name)); } } x.BuildOrder(); x.DropTable(); return x;
        }
        public static List<List<string>> Rows(string s) => Csv(s); static List<List<string>> Csv(string s)
        {
            var r = new List<List<string>>(); var row = new List<string>(); var b = new StringBuilder(); bool q = false; if (s.Length > 0 && s[0] == '\uFEFF') s = s.Substring(1); void End() { row.Add(b.ToString()); b.Clear(); }
            for (int i = 0; i < s.Length; i++) { char c = s[i]; if (q) { if (c == '"') { if (i + 1 < s.Length && s[i + 1] == '"') { b.Append('"'); i++; } else q = false; } else b.Append(c); } else if (c == '"') q = true; else if (c == ',') End(); else if (c == '\n' || c == '\r') { if (c == '\r' && i + 1 < s.Length && s[i + 1] == '\n') i++; End(); if (row.Count > 1 || row[0].Length > 0) r.Add(row); row = new List<string>(); } else b.Append(c); }
            if (b.Length > 0 || row.Count > 0) { End(); r.Add(row); } return r;
        }
        static string Cell(string s) => s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 || s.StartsWith(" ") ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        /// <summary>결과를 파일로: 확장자가 형식 (efu · csv · tsv · txt · json)</summary>
        public static int Save(string file, Index x, IEnumerable<int> ids, System.Threading.CancellationToken ct = default(System.Threading.CancellationToken)) { try { using (var w = new StreamWriter(file, false, new UTF8Encoding(Path.GetExtension(file).ToLowerInvariant() != ".efu"))) return Write(w, Path.GetExtension(file).TrimStart('.').ToLowerInvariant(), x, ids, true, ct); } catch (OperationCanceledException) { File.Delete(file); throw; } }
        public static int Write(TextWriter w, string kind, Index x, IEnumerable<int> ids, bool header = true, System.Threading.CancellationToken ct = default(System.Threading.CancellationToken))
        {
            string T_(uint t) => t == 0 ? "" : Index.Time(t).ToString("yyyy-MM-dd HH:mm:ss"); int n = 0; if (header) { if (kind == "efu") w.Write("Filename,Size,Date Modified,Date Created,Attributes\r\n"); else if (kind == "csv") w.Write(string.Join(",", new[] { "이름", "폴더", "크기", "수정한 날짜", "만든 날짜", "속성" }.Select(I18n.T)) + "\r\n"); else if (kind == "tsv") w.Write(string.Join("\t", new[] { "이름", "폴더", "크기", "수정한 날짜", "만든 날짜", "속성" }.Select(I18n.T)) + "\r\n"); } if (kind == "json") w.Write("[");
            foreach (var chunk in Chunk(ids)) { ct.ThrowIfCancellationRequested(); x.Lock.EnterReadLock(); try { foreach (var e in chunk) { if (x.IsDead(e)) continue; string p = x.FullPath(e); bool d = x.IsDir(e); switch (kind) { case "efu": w.Write(Cell(d && !p.EndsWith("\\") ? p + "\\" : p) + "," + (d ? "" : x.Size(e).ToString()) + "," + Ft(x.Written(e)) + "," + Ft(x.Created(e)) + "," + x.Attr(e) + "\r\n"); break; case "csv": w.Write(string.Join(",", new[] { x.Name(e), x.Folder(e), d ? "" : x.Size(e).ToString(), T_(x.Written(e)), T_(x.Created(e)), GCol.AttrText(x.Attr(e)) }.Select(Cell)) + "\r\n"); break; case "tsv": w.Write(string.Join("\t", x.Name(e), x.Folder(e), d ? "" : x.Size(e).ToString(), T_(x.Written(e)), T_(x.Created(e)), GCol.AttrText(x.Attr(e))) + "\r\n"); break; case "json": w.Write((n > 0 ? ",\n" : "\n") + MiniJson.Write(MiniJson.O("path", p, "dir", d, "size", d ? null : (object)(double)x.Size(e), "modified", T_(x.Written(e)), "created", T_(x.Created(e))))); break; default: w.Write(p + "\r\n"); break; } n++; } } finally { x.Lock.ExitReadLock(); } }
            if (kind == "json") w.Write("\n]\n"); return n;
        }
        static string Ft(uint s) => s == 0 ? "" : ((s + 11644473600L) * 10_000_000).ToString(); static IEnumerable<List<int>> Chunk(IEnumerable<int> ids) { var l = new List<int>(5000); foreach (var i in ids) { l.Add(i); if (l.Count == 5000) { yield return l; l = new List<int>(5000); } } if (l.Count > 0) yield return l; }
    }
#endif
}

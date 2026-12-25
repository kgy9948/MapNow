// 명령 줄 찾기:  swifthaul find <찾기 말> [옵션]  — Everything 의 es.exe 와 비슷한 옵션. 켜져 있는 SwiftHaul 이 있으면 그 색인에 묻고, 없으면 저장된 색인을 열어 따라잡은 뒤 찾음
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using NowKit;

namespace MapNow.Find
{
    public static class FindCli
    {
        static string Pipe => "SwiftHaul.find." + Process.GetCurrentProcess().SessionId + App.Test;
        public static readonly string[] Help = { "find <찾기 말> [옵션]", "모든 드라이브에서 이름으로 찾기 (찾기 말은 Everything 과 같음)", "  -n <개수>  -o <건너뛸 개수>  -s <name|path|size|time|created|ext>  -desc", "개수 · 순서", "  -r  -i  -w  -p  -a", "정규식 · 대소문자 구분 · 낱말 전체 · 경로까지 · 악센트 구분", "  -path <폴더>  -parent <폴더>  /ad  /a-d", "이 폴더 아래 · 바로 안 · 폴더만 · 파일만", "  -size  -dm  -dc  -attrib  -name", "함께 보일 것 (기본은 전체 경로)", "  -csv  -tsv  -txt  -efu  -json  -export <파일>", "형식 · 파일로 저장 (확장자가 형식)", "  -count  -total-size", "개수만 · 크기 합만" };

        /// <summary>종료 코드: 0 찾음 · 1 없음 · 2 잘못된 말 · 4 색인을 쓸 수 없음</summary>
        public static int Run(List<string> a)
        {
            if (Cli.Json && !a.Contains("-json")) a.Add("-json"); if (a.Count == 0) { Cli.Err(I18n.T("찾을 말을 주세요. 예: swifthaul find \"사진 *.jpg\" -n 20")); return 2; } string outFile = null; for (int i = 0; i < a.Count - 1; i++) if (Opt(a[i]) == "export") { outFile = Path.GetFullPath(a[i + 1]); a[i + 1] = outFile; }
            try { using (var c = new NamedPipeClientStream(".", Pipe, PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Identification)) { c.Connect(250); var b = Encoding.UTF8.GetBytes(MiniJson.Write(a.Cast<object>().ToList()) + "\n"); c.Write(b, 0, b.Length); c.Flush(); using (var r = new StreamReader(c, new UTF8Encoding(false))) { var buf = new char[8192]; int k; var tail = new StringBuilder(); while ((k = r.Read(buf, 0, buf.Length)) > 0) { tail.Append(buf, 0, k); if (tail.Length > 40) { Console.Out.Write(tail.ToString(0, tail.Length - 20)); tail.Remove(0, tail.Length - 20); } } var t = tail.ToString(); int z = t.LastIndexOf('\u0001'); if (z >= 0) { Console.Out.Write(t.Substring(0, z)); return int.TryParse(t.Substring(z + 1), out int code) ? code : 4; } Console.Out.Write(t); return 4; } } }
            catch (TimeoutException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
            var h = Hub.Start(); try { var sw = Stopwatch.StartNew(); h.Seen(true); while (h.Busy) { if (!Cli.Quiet && sw.ElapsedMilliseconds > 800) Cli.Progress(h.Status); if (sw.Elapsed > TimeSpan.FromMinutes(15)) return 4; Thread.Sleep(30); } Cli.ProgressEnd(); return Exec(a, h.X, Console.Out, CancellationToken.None); } finally { h.Stop(); }
        }
        static string Opt(string s) => s.Length > 1 && (s[0] == '-' || s[0] == '/') ? s.TrimStart('-', '/').ToLowerInvariant() : "";
        static string Q(string p) => "\"" + p.Trim('"').TrimEnd('\\') + "\"";
        public static int Exec(List<string> a, Index x, TextWriter w, CancellationToken ct)
        {
            var o = new QOpt { Keyboard = false }; var q = new List<string>(); int n = int.MaxValue, skip = 0; string sort = "name", kind = null, file = null; bool? desc = null; bool count = false, total = false; var cols = new List<string>(); bool raw = false;
            for (int i = 0; i < a.Count; i++)
            {
                string s = a[i], k = raw ? "" : Opt(s); string Next() { if (i + 1 >= a.Count) throw new QueryError(s); return a[++i]; } int Int() { var v = Next(); if (!int.TryParse(v, out int z) || z < 0) throw new QueryError(s + " " + v); return z; }
                try { switch (k) { case "": if (s == "--") raw = true; else q.Add(s); break; case "n": case "maxresults": n = Int(); break; case "o": case "offset": case "viewportoffset": skip = Int(); break; case "s": if (i + 1 < a.Count && Sorts(a[i + 1]) != null) sort = Sorts(a[++i]); else sort = "path"; break; case "sort": { var v = Next(); if (v.EndsWith("-descending")) { desc = true; v = v.Substring(0, v.Length - 11); } else if (v.EndsWith("-ascending")) { desc = false; v = v.Substring(0, v.Length - 10); } sort = Sorts(v) ?? throw new QueryError(v); break; } case "desc": case "sort-descending": desc = true; break; case "asc": case "sort-ascending": desc = false; break; case "on": sort = "name"; break; case "o-n": sort = "name"; desc = true; break; case "os": sort = "size"; desc = false; break; case "o-s": sort = "size"; desc = true; break; case "oe": sort = "ext"; break; case "od": sort = "time"; desc = false; break; case "o-d": sort = "time"; desc = true; break;
                        case "r": case "regex": o.Regex = true; break; case "i": case "case": o.Case = true; break; case "w": case "ww": case "whole-word": case "whole-words": o.Word = true; break; case "p": case "match-path": o.Path = true; break; case "a": case "diacritics": o.Marks = true; break; case "ad": q.Add("folder:"); break; case "a-d": q.Add("file:"); break; case "path": q.Add("under:" + Q(Path.GetFullPath(Next()))); break; case "parent": q.Add("parent:" + Q(Path.GetFullPath(Next()))); break;
                        case "size": case "dm": case "dc": case "attrib": case "name": cols.Add(k); break; case "date-modified": cols.Add("dm"); break; case "date-created": cols.Add("dc"); break; case "attributes": cols.Add("attrib"); break; case "csv": case "tsv": case "txt": case "efu": case "json": kind = k; break; case "export": file = Next(); break; case "count": case "get-result-count": count = true; break; case "total-size": case "get-total-size": total = true; break; default: if (k.StartsWith("export-") && k.Length <= 11) { kind = k.Substring(7); file = Next(); break; } throw new QueryError(s); } }
                catch (QueryError ex) { w.WriteLine(I18n.F("모르는 옵션: {0}", ex.Message)); return 2; }
            }
            string text; if (o.Regex) { var rest = q.Where(z => z.StartsWith("under:") || z.StartsWith("parent:") || z == "folder:" || z == "file:"); text = string.Join(" ", rest) + " regex:\"" + string.Join(" ", q.Except(rest)) + "\""; o.Regex = false; } else text = string.Join(" ", q.Select(z => z.IndexOf(' ') > 0 && z.IndexOfAny("\"|<>!:".ToCharArray()) < 0 && q.Count > 1 ? "\"" + z + "\"" : z));
            Result r; try { r = Search.Run(x, Query.Parse(text, o), sort, desc ?? (sort == "size" || sort == "time" || sort == "created"), false, ct, RunLog.I); } catch (QueryError ex) { w.WriteLine(I18n.T(ex.Message)); return 2; }
            var ids = r.Ids.Skip(skip).Take(n); if (count) { w.WriteLine(r.Ids.Length); return r.Ids.Length > 0 ? 0 : 1; } if (total) { long t = 0; x.Lock.EnterReadLock(); try { foreach (var e in r.Ids) if (!x.IsDir(e)) t += x.Size(e); } finally { x.Lock.ExitReadLock(); } w.WriteLine(t); return 0; } if (file != null) { if (kind != null && Path.GetExtension(file).Length == 0) file += "." + kind; int c = ListFile.Save(file, x, ids); w.WriteLine(I18n.F("{0}개를 저장했습니다: {1}", c.ToString("N0"), file)); return 0; }
            if (kind != null) ListFile.Write(w, kind, x, ids); else { var l = ids.ToList(); x.Lock.EnterReadLock(); try { foreach (var e in l) { if (x.IsDead(e)) continue; var b = new StringBuilder(); foreach (var c in cols) if (c == "size") b.Append((x.IsDir(e) ? "" : x.Size(e).ToString()).PadLeft(14) + " "); else if (c == "dm" || c == "dc") b.Append(GCol.D(Index.Time(c == "dm" ? x.Written(e) : x.Created(e))).PadRight(16) + " "); else if (c == "attrib") b.Append(GCol.AttrText(x.Attr(e)).PadRight(6) + " "); b.Append(cols.Contains("name") ? x.Name(e) : x.FullPath(e)); w.WriteLine(b); } } finally { x.Lock.ExitReadLock(); } } return r.Ids.Length > 0 ? 0 : 1;
        }
        static string Sorts(string s) { switch (s.ToLowerInvariant()) { case "name": case "n": return "name"; case "path": case "p": return "path"; case "size": return "size"; case "time": case "dm": case "date": case "date-modified": return "time"; case "created": case "dc": case "date-created": return "created"; case "ext": case "extension": case "type": return "ext"; case "run-count": case "runs": return "runs"; case "attributes": return "attr"; } return null; }

        /// <summary>켜져 있는 앱 쪽: 이 사용자의 프로그램만 물을 수 있음</summary>
        public static void Listen()
        {
            var th = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        var s = new PipeSecurity(); using (var id = WindowsIdentity.GetCurrent()) s.AddAccessRule(new PipeAccessRule(id.User, PipeAccessRights.FullControl, AccessControlType.Allow)); s.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
                        var p = new NamedPipeServerStream(Pipe, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.None, 65536, 65536, s); p.WaitForConnection(); ThreadPool.QueueUserWorkItem(_ => { using (p) try { var b = new List<byte>(); int c; while ((c = p.ReadByte()) >= 0 && c != '\n' && b.Count < 1 << 16) b.Add((byte)c); var a = (MiniJson.Arr(MiniJson.Parse(Encoding.UTF8.GetString(b.ToArray()))) ?? new List<object>()).OfType<string>().ToList(); RunLog.Load(); var h = Hub.Start(); h.Wake(); for (int i = 0; i < 3000 && h.Busy; i++) Thread.Sleep(100); using (var w = new StreamWriter(p, new UTF8Encoding(false), 1 << 16, true)) { int code; try { code = Exec(a, h.X, w, CancellationToken.None); } catch (Exception ex) when (!(ex is IOException)) { w.WriteLine(ex.Message); code = 4; } w.Write("\u0001" + code); } p.WaitForPipeDrain(); } catch (Exception ex) { if (!(ex is IOException)) Kit.Log("찾기 명령: " + ex.Message); } });
                    }
                    catch (Exception ex) { Kit.Log("찾기 명령 받기 실패: " + ex.Message); Thread.Sleep(2000); }
                }
            }) { IsBackground = true, Name = "findpipe" }; th.Start();
        }
    }
}

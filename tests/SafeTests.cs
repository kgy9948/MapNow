// 파일을 잃을 수 있는 일들: 미러 · 같은 이름 · 정션 · 반쯤 실패 · 되돌리기 · 휴지통 · 폴더 맞추기 · 포맷 막기. 모두 시험 폴더 안에서만
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using NowKit;
namespace MapNow
{
    static partial class Tests
    {
        static string Dir_(string n) { var d = Path.Combine(R, n); if (Directory.Exists(d)) Engine.DeleteTree(d); Directory.CreateDirectory(d); return d; }
        static void F_(string p, string t) { Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, t); }
        static bool Junction(string at, string to) => Links.Create(3, at, to) == null && Native.IsLink(at);
        static Job Run_(JobSpec s) { var j = new Job(s); Engine.Run(j); return j; }
        static string Txt_(string p) => File.Exists(p) ? File.ReadAllText(p) : "없음";
        static void Deny(string d, bool on) { using (var id = WindowsIdentity.GetCurrent()) { var s = Directory.GetAccessControl(d); var r = new FileSystemAccessRule(id.User, FileSystemRights.ListDirectory, AccessControlType.Deny); if (on) s.AddAccessRule(r); else s.RemoveAccessRule(r); Directory.SetAccessControl(d, s); } }

        static void T_SafeMirror()
        {
            string d = Dir_("미러"), a = d + @"\원본", b = d + @"\백업"; Bin.TestRoot = Path.Combine(R, "bin-m"); F_(a + @"\안\하나.txt", "1"); F_(a + @"\밖.txt", "2"); JobSpec M(bool purge) => new JobSpec { Sources = { a }, Dest = b, Mirror = true, MirrorPurge = purge, Conflict = Conflict.Changed }; Run_(M(false)); F_(b + @"\원본\안\옛것.txt", "귀한 것"); F_(b + @"\원본\남은 것.txt", "x");
            foreach (var purge in new[] { false, true }) { Deny(a + @"\안", true); try { var j = Run_(M(purge)); Eq("못 읽은 폴더가 있으면 지우지 않음", Txt_(b + @"\원본\안\옛것.txt") + Txt_(b + @"\원본\안\하나.txt") + Txt_(b + @"\원본\남은 것.txt"), "귀한 것1x"); Eq("까닭을 알림", j.Failed.Count == 1 && j.Notes.Count > 0, true); } finally { Deny(a + @"\안", false); } }
            string far = d + @"\먼 곳"; F_(far + @"\사진.txt", "사진"); Eq("정션 만들기", Junction(b + @"\원본\연결", far), true); Run_(M(true)); Eq("정션 너머는 그대로", Txt_(far + @"\사진.txt"), "사진"); Eq("연결만 지움", Native.Exists(b + @"\원본\연결"), false); Eq("남는 것은 지움", File.Exists(b + @"\원본\남은 것.txt"), false);
            var rule = Bin.Rule; try { Bin.Rule = p => (false, 0); F_(b + @"\원본\남은 것.txt", "x"); var j = Run_(M(false)); Eq("휴지통이 없으면 그대로 두고 알림", File.Exists(b + @"\원본\남은 것.txt") && j.Notes.Any(n => n.Contains("--purge")), true); } finally { Bin.Rule = rule; } var k = Run_(M(false)); Eq("휴지통으로", Bin.List().Any(e => e.Name == "남은 것.txt"), true); Bin.TestRoot = null;
        }
        static void T_SafeSameNames()
        {
            string big = new string('가', 5 << 20); foreach (var op in new[] { OpKind.Copy, OpKind.Move }) foreach (var c in new[] { Conflict.Overwrite, Conflict.Skip, Conflict.Rename, Conflict.Newer, Conflict.Changed }) foreach (var over in new[] { false, true })
                    {
                        string d = Dir_("같은 이름"); for (int i = 0; i < 6; i++) { F_(d + @"\" + i + @"\x.txt", "내용 " + i); F_(d + @"\" + i + @"\폴더\y.txt", "안 " + i); F_(d + @"\" + i + @"\큰.bin", i + (i < 2 ? big : "")); } string to = d + @"\모음"; Directory.CreateDirectory(to); if (over) F_(to + @"\x.txt", "있던 것"); var s = new JobSpec { Op = op, Dest = to, Conflict = c }; for (int i = 0; i < 6; i++) foreach (var n in new[] { "x.txt", "폴더", "큰.bin" }) s.Sources.Add(d + @"\" + i + @"\" + n); Run_(s);
                        var all = new HashSet<string>(Directory.GetFiles(d, "*", SearchOption.AllDirectories).Select(f => new string(File.ReadAllText(f).Take(20).ToArray()))); int lost = 0; for (int i = 0; i < 6; i++) { if (!all.Contains("내용 " + i)) lost++; if (!all.Contains("안 " + i)) lost++; if (!all.Any(x => x.StartsWith(i + (i < 2 ? "가" : "")) )) lost++; } if (lost > 0) Eq(op + " " + c + " " + over + ": 잃은 것", lost, 0); else _ok++; if (Directory.GetFiles(d, "*mapnow~*", SearchOption.AllDirectories).Length > 0) Eq("남은 임시 파일", 1, 0);
                    }
            string e = Dir_("함께 고름"); F_(e + @"\가\a.txt", "a"); F_(e + @"\가\나\b.txt", "b"); Directory.CreateDirectory(e + @"\to"); var j = Run_(new JobSpec { Op = OpKind.Move, Dest = e + @"\to", Sources = { e + @"\가\a.txt", e + @"\가", e + @"\가\나\b.txt" }, Conflict = Conflict.Skip }); Eq("폴더와 그 안의 것을 함께 옮김", j.State + Txt_(e + @"\to\가\a.txt") + Txt_(e + @"\to\가\나\b.txt"), "Doneab");
        }
        static void T_SafeLinks()
        {
            string d = Dir_("정션"), real = d + @"\진짜", j = d + @"\연결"; F_(real + @"\유일.txt", "하나뿐"); File.WriteAllBytes(real + @"\큰.bin", new byte[9 << 20]); Junction(j, real); foreach (var c in new[] { Conflict.Overwrite, Conflict.Changed, Conflict.Rename, Conflict.Skip }) { Run_(new JobSpec { Op = OpKind.Move, Dest = j, Sources = { real + @"\유일.txt", real + @"\큰.bin" }, Conflict = c }); Eq("정션을 지나 제자리로 " + c, Txt_(real + @"\유일.txt") + Directory.GetFiles(real).Length + new FileInfo(real + @"\큰.bin").Length, "하나뿐2" + (9 << 20)); }
            // 합칠 때 안쪽의 정션
            string a = d + @"\가", b = d + @"\나"; F_(a + @"\속\z.txt", "z"); Directory.CreateDirectory(b + @"\가"); Junction(b + @"\가\속", a + @"\속"); foreach (var op in new[] { OpKind.Copy, OpKind.Move }) { Run_(new JobSpec { Op = op, Dest = b, Sources = { a }, Conflict = Conflict.Overwrite }); Eq("안쪽 정션 " + op, Txt_(a + @"\속\z.txt"), "z"); }
            string err = "ok"; var x = Run_(new JobSpec { Dest = j, Sources = { real } }); Eq("자기 안으로 (정션)", x.State + "" + Directory.GetDirectories(real).Length, "Failed0"); _ = err; string to = d + @"\옮길 곳"; Directory.CreateDirectory(to); Engine.DeleteTree(j); Eq("연결만 지워짐", Txt_(real + @"\유일.txt"), "하나뿐");
        }
        static void T_SafeHalf()
        {
            string d = Dir_("반쯤"), src = d + @"\s.bin", dst = d + @"\to\s.bin"; File.WriteAllBytes(src, new byte[5 << 20]); F_(dst, "옛 내용"); File.SetAttributes(dst, FileAttributes.ReadOnly); using (var h = new FileStream(src, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) { h.Lock(3 << 20, 100000); var j = Run_(new JobSpec { Dest = d + @"\to", Sources = { src }, Conflict = Conflict.Overwrite, Retries = 0 }); Eq("덮어쓰다 실패하면 옛 파일이 남음", j.State + Txt_(dst), "Failed옛 내용"); Eq("임시 파일 없음", Directory.GetFiles(d + @"\to").Length, 1); }
            var k = Run_(new JobSpec { Dest = d + @"\to", Sources = { src }, Conflict = Conflict.Overwrite, Verify = true }); Eq("읽기 전용도 덮어씀", k.State + "" + new FileInfo(dst).Length, "Done" + (5 << 20)); File.SetAttributes(dst, FileAttributes.Normal);
            string ln = new string('긴', 80) + new string('n', 170) + ".bin"; var L = Path.Combine(d, ln); using (var f = File.Create(@"\\?\" + L)) f.SetLength(9 << 20); foreach (var op in new[] { OpKind.Copy, OpKind.Move }) { string to = Dir_("반쯤\\긴" + op); var j = Run_(new JobSpec { Op = op, Dest = to, Sources = { L }, Conflict = Conflict.Overwrite }); Eq("긴 이름의 큰 파일 " + op, j.State + "" + Native.Exists(Path.Combine(to, ln)), "DoneTrue"); }
            string e = Dir_("빼고"); F_(e + @"\폴더\a.txt", "a"); F_(e + @"\폴더\b.tmp", "b"); Directory.CreateDirectory(e + @"\to"); Run_(new JobSpec { Op = OpKind.Move, Dest = e + @"\to", Sources = { e + @"\폴더" }, Exclude = { "*.tmp" } }); Eq("뺀 파일은 남음", Txt_(e + @"\폴더\b.tmp") + Txt_(e + @"\to\폴더\a.txt") + File.Exists(e + @"\to\폴더\b.tmp"), "baFalse");
            // 큰 파일을 쓰는 동안 그 자리에 같은 이름이 생김
            string g = Dir_("그 사이"); File.WriteAllBytes(g + @"\big.bin", new byte[40 << 20]); Directory.CreateDirectory(g + @"\to"); var q = new Job(new JobSpec { Dest = g + @"\to", Sources = { g + @"\big.bin" }, Conflict = Conflict.Overwrite, LimitMBps = 20 }); var th = new Thread(() => Engine.Run(q)); th.Start(); Until(() => Directory.GetFiles(g + @"\to").Length > 0); File.WriteAllText(g + @"\to\big.bin", "새로 생긴 것"); th.Join(); Eq("그 사이 생긴 것은 그대로", Txt_(g + @"\to\big.bin") + Directory.GetFiles(g + @"\to").Length, "새로 생긴 것2"); Engine.DeleteTree(d);
        }
        static void T_SafeUndo()
        {
            string d = Dir_("되돌리기2"); Bin.TestRoot = Path.Combine(R, "bin-u"); var bad = new List<string>(); void Copy() { if (Directory.Exists(d)) Engine.DeleteTree(d); F_(d + @"\원본\a.txt", "a"); F_(d + @"\원본\안\b.txt", "b"); F_(d + @"\낱개.txt", "c"); Directory.CreateDirectory(d + @"\to"); Go_(new JobSpec { Dest = d + @"\to", Sources = { d + @"\원본", d + @"\낱개.txt" }, Conflict = Conflict.Skip }); }
            Copy(); Thread.Sleep(2100); File.WriteAllText(d + @"\to\낱개.txt", "고침"); bad = UndoLog.Undo(null); Eq("고친 복사본은 그대로, 나머지는 되돌림", bad.Count + Txt_(d + @"\to\낱개.txt") + Directory.Exists(d + @"\to\원본"), "1고침False"); Copy(); File.Copy(d + @"\낱개.txt", d + @"\to\원본\안\남의 것.txt"); bad = UndoLog.Undo(null); Eq("무엇을 더 넣은 폴더는 그대로", bad.Count + Txt_(d + @"\to\원본\안\남의 것.txt") + File.Exists(d + @"\to\낱개.txt"), "1cFalse"); Copy(); File.Delete(d + @"\to\원본\a.txt"); Eq("일부를 지운 폴더도 그대로", UndoLog.Undo(null).Count + Txt_(d + @"\to\원본\안\b.txt"), "1b");
            UndoLog.Clear(); Ops.Mkdir(d, "새 폴더"); F_(d + @"\새 폴더\일.txt", "한 시간 쓴 것"); bad = UndoLog.Undo(null); Eq("새 폴더에 넣은 것", bad.Count + Txt_(d + @"\새 폴더\일.txt"), "1한 시간 쓴 것"); Eq("못 했으면 목록에 남음", UndoLog.Next != null, true); File.Delete(d + @"\새 폴더\일.txt"); Eq("비우면 됨", UndoLog.Undo(null).Count + "" + Directory.Exists(d + @"\새 폴더"), "0False");
            F_(d + @"\새.txt", ""); UndoLog.Clear(); UndoLog.Made(d + @"\새.txt"); UndoLog.Undo(null); F_(d + @"\새.txt", "다른 것"); Wait(Ops.Delete(new[] { It(d + @"\새.txt") }, d, false)); UndoLog.Undo(null); Eq("지운 것 되살림", Txt_(d + @"\새.txt"), "다른 것");
            // 되돌릴 수 없는 일 뒤에는 말없이 앞의 일을 되돌리지 않음
            Copy(); var first = UndoLog.Next; Wait(Ops.Delete(new[] { It(d + @"\낱개.txt") }, d, true)); Eq("완전히 지운 뒤", UndoLog.Next.Dead + "" + (UndoLog.Real == first), "TrueTrue"); UndoLog.Undo(null); Eq("앞의 일은 그대로", Directory.Exists(d + @"\to\원본") && UndoLog.Next == first, true); UndoLog.Clear(); F_(d + @"\to\낱개.txt", "z"); F_(d + @"\낱개.txt", "덮을 것"); var ow = Jobs.Add(new JobSpec { Dest = d + @"\to", Sources = { d + @"\낱개.txt" }, Conflict = Conflict.Overwrite }); Wait(ow); Until(() => UndoLog.Next != null, 3000); Eq("덮어쓰기만 한 일", UndoLog.Next?.Dead, true); Bin.TestRoot = null; UndoLog.Clear();
        }
        /// <summary>다른 디스크로 옮기다 멈춘 것 · 잠긴 파일이 있던 것을 되돌림</summary>
        static void T_SafeUndoHalfMove()
        {
            string other = Path.Combine(Path.GetTempPath(), "swifthaul-half-" + Guid.NewGuid().ToString("N").Substring(0, 6)); if (Native.SameVolume(R, Path.GetTempPath())) return; Directory.CreateDirectory(other); Bin.TestRoot = Path.Combine(R, "bin-h"); try
            {
                string d = Dir_("반쯤 이동"); F_(d + @"\원본\a.txt", "a"); F_(d + @"\원본\안\잠김.txt", "잠김"); F_(d + @"\원본\안\b.txt", "b"); var a = Snap(d); using (new FileStream(d + @"\원본\안\잠김.txt", FileMode.Open, FileAccess.Read, FileShare.Read)) { var j = Go_(new JobSpec { Op = OpKind.Move, Dest = other, Sources = { d + @"\원본" }, Conflict = Conflict.Skip }); Eq("잠긴 것은 원본에 남음", j.State + Txt_(d + @"\원본\안\잠김.txt") + File.Exists(d + @"\원본\a.txt"), "Failed잠김False"); } var bad = UndoLog.Undo(null); Eq("반쯤 한 이동을 되돌림", Snap(d), a); Eq("까닭 없음", string.Join(";", bad), ""); Eq("그쪽은 빔", Directory.GetFileSystemEntries(other).Length, 0);
                // 도중에 그만둠
                d = Dir_("멈춘 이동"); for (int i = 0; i < 30; i++) { Directory.CreateDirectory(d + @"\원본\" + i % 5); File.WriteAllBytes(d + @"\원본\" + i % 5 + @"\" + i + ".bin", Enumerable.Repeat((byte)i, 1 << 20).ToArray()); } string Sum_() => string.Join("|", Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).Select(x => x.Substring(d.Length) + new FileInfo(x).Length + "/" + File.ReadAllBytes(x)[0])); a = Sum_(); UndoLog.Clear(); var q = Jobs.Add(new JobSpec { Op = OpKind.Move, Dest = other, Sources = { d + @"\원본" }, Conflict = Conflict.Skip, LimitMBps = 15 }); Until(() => q.DoneFiles > 4); q.Cancel(); Until(() => q.State == JobState.Canceled && UndoLog.Next != null); Eq("잃은 것 없음", Directory.GetFiles(d, "*", SearchOption.AllDirectories).Length + Directory.GetFiles(other, "*", SearchOption.AllDirectories).Length >= 30, true); bad = UndoLog.Undo(null); Eq("멈춘 이동을 되돌림", Sum_(), a); Eq("멈춘 이동: 까닭 없음", string.Join(";", bad), "");
            }
            finally { Engine.DeleteTree(other); Bin.TestRoot = null; UndoLog.Clear(); }
        }
        static void T_SafeBin()
        {
            string d = Dir_("휴지통 규칙"); Bin.TestRoot = Path.Combine(R, "bin-r"); var rule = Bin.Rule; F_(d + @"\작은.txt", "1"); F_(d + @"\큰 폴더\a.txt", new string('x', 5000)); Job Del(params string[] n) { var j = Ops.Delete(n.Select(x => It(d + "\\" + x)).ToArray(), d, false); Wait(j); return j; }
            try { Bin.Rule = p => (false, 0); var j = Del("작은.txt"); Eq("휴지통이 꺼져 있으면 지우지 않음", j.Failed.Count + Txt_(d + @"\작은.txt"), "11"); Bin.Rule = p => (true, 3000); j = Del("작은.txt", "큰 폴더"); Eq("휴지통보다 큰 것만 남음", j.Failed.Count + "" + File.Exists(d + @"\작은.txt") + Directory.Exists(d + @"\큰 폴더"), "1FalseTrue"); } finally { Bin.Rule = rule; }
            foreach (var n in new[] { "a", "b", "c" }) F_(d + @"\" + n + ".txt", n); using (new FileStream(d + @"\b.txt", FileMode.Open, FileAccess.Read, FileShare.Read)) { var j = Del("a.txt", "b.txt", "c.txt"); Eq("하나가 잠겨도 나머지는 지움", j.Failed.Count + "" + File.Exists(d + @"\a.txt") + File.Exists(d + @"\b.txt") + File.Exists(d + @"\c.txt"), "1FalseTrueFalse"); } Bin.TestRoot = null; Eq("네트워크에는 휴지통 없음", Bin.Rule_(@"\\server\share\x").on, false); UndoLog.Clear();
        }
        static void T_SafeMoveAway()
        {
            string d = Dir_("보내고 지우기"), far = d + @"\먼 곳"; F_(d + @"\폴더\보냄.txt", "1"); F_(d + @"\폴더\고침.txt", "2"); F_(d + @"\폴더\안\뺌.txt", "3"); F_(far + @"\z.txt", "z"); Junction(d + @"\폴더\연결", far); var s = Ops.Snap.Of(new[] { d + @"\폴더" }).Only(new[] { d + @"\폴더\보냄.txt", d + @"\폴더\고침.txt" }); File.WriteAllText(d + @"\폴더\고침.txt", "고침"); F_(d + @"\폴더\새것.txt", "4"); var j = new Job(new JobSpec()); s.Remove(j); Eq("보낸 그대로인 것만 지움", string.Join(",", Directory.GetFiles(d + @"\폴더", "*").Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal)) + Txt_(d + @"\폴더\안\뺌.txt") + Txt_(far + @"\z.txt") + j.Notes.Count, "고침.txt,새것.txt3z1");
            // ZIP 으로 이동 · 같은 이름
            string zip = d + @"\모음.zip"; F_(d + @"\z\가.txt", "처음"); Wait(Ops.Pack(new[] { It(d + @"\z\가.txt") }, d, zip, 5, null, null)); F_(d + @"\z\가.txt", "나중"); var m = Ops.Transfer(new[] { It(d + @"\z\가.txt") }, d + @"\z", "arc:" + zip + "|", true, new JobSpec { Conflict = Conflict.Ask }); Until(() => m.State != JobState.Running && m.State != JobState.Queued); Eq("ZIP 안의 같은 이름: 묻지 못하면 그대로", Txt_(d + @"\z\가.txt"), "나중"); m = Ops.Transfer(new[] { It(d + @"\z\가.txt") }, d + @"\z", "arc:" + zip + "|", true, new JobSpec { Conflict = Conflict.Overwrite }); Wait(m); Eq("ZIP 으로 이동", File.Exists(d + @"\z\가.txt"), false); string e = "ok"; F_(d + @"\1\같음.txt", "1"); F_(d + @"\2\같음.txt", "2"); try { Ops.Transfer(new[] { It(d + @"\1\같음.txt"), It(d + @"\2\같음.txt") }, d, "arc:" + zip + "|", true); } catch (IOException) { e = "막음"; } Eq("같은 이름 둘을 ZIP 으로", e + Txt_(d + @"\1\같음.txt") + Txt_(d + @"\2\같음.txt"), "막음12");
            // 깨진 압축 파일이 있던 파일을 망치지 않음
            var b = File.ReadAllBytes(zip); string t = d + @"\풀기"; F_(t + @"\가.txt", "있던 것"); var body = Encoding.UTF8.GetBytes("나중"); for (int i = 0; i + 6 <= b.Length; i++) if (b.Skip(i).Take(6).SequenceEqual(body)) { b[i] ^= 0x55; break; } File.WriteAllBytes(d + @"\깨짐.zip", b); try { ZipNow.Archive.Extract(ZipNow.Archive.Open(d + @"\깨짐.zip", null), t, null, ZipNow.Conflict.Overwrite, null, default(CancellationToken)); } catch (Exception) { } Eq("깨진 압축", Txt_(t + @"\가.txt") + Directory.GetFiles(t).Length, "있던 것1"); ZipNow.Archive.Extract(ZipNow.Archive.Open(zip, null), t, null, ZipNow.Conflict.Overwrite, null, default(CancellationToken)); Eq("성한 압축은 덮어씀", Txt_(t + @"\가.txt"), "나중");
        }
        static void T_SafeSync()
        {
            string d = Dir_("맞추기"), a = d + @"\왼", b = d + @"\오"; F_(a + @"\같은.txt", "1"); F_(b + @"\같은.txt", "1"); F_(b + @"\사진\귀한.jpg", "j"); F_(b + @"\사진\메모.txt", "t"); F_(b + @"\남는.txt", "n"); string P(bool sub, string f) { var l = FolderDiff.Compare(a, b, sub, true, f, null, default(CancellationToken)); FolderDiff.Plan(l, 1); return string.Join(",", l.Where(x => x.Act == 2).Select(x => x.Rel)); } Eq("거르면 폴더째 지우지 않음", P(true, "*.txt"), @"남는.txt,사진\메모.txt"); Eq("하위를 안 보면 폴더는 그대로", P(false, ""), "남는.txt"); Eq("모두 비교하면 폴더째", P(true, ""), "남는.txt,사진"); Deny(b + @"\사진", true); string e = "ok"; try { F_(a + @"\사진\x.txt", "x"); P(true, ""); } catch (Exception) { e = "멈춤"; } finally { Deny(b + @"\사진", false); } Eq("못 읽는 폴더가 있으면 멈춤", e, "멈춤");
        }
        static void T_SafeRename()
        {
            string d = Dir_("이름들"); foreach (var n in "abcde") F_(d + "\\" + n, n + ""); F_(d + @"\자리", "z"); var er = new List<string>(); var u = NameTool.Run(new List<(string, string)> { (d + @"\a", "b"), (d + @"\b", "c"), (d + @"\c", "a"), (d + @"\d", "새 d"), (d + @"\e", "자리") }, er); Eq("서로 맞물린 이름", Txt_(d + @"\b") + Txt_(d + @"\c") + Txt_(d + @"\a") + Txt_(d + @"\새 d") + Txt_(d + @"\e") + Txt_(d + @"\자리"), "abcdez"); Eq("못 바꾼 것 하나", er.Count + "/" + u.Count, "1/4"); er.Clear(); NameTool.Run(new List<(string, string)> { (d + @"\a", "A") }, er); Eq("대소문자만", Directory.GetFiles(d).Any(f => Path.GetFileName(f) == "A") + "" + er.Count, "True0"); er.Clear(); NameTool.Run(new List<(string, string)> { (d + @"\b", "x"), (d + @"\c", "b") }, er); Eq("앞이 비워지면 이어서", Txt_(d + @"\x") + Txt_(d + @"\b") + er.Count, "ab0"); Eq("남은 임시 이름 없음", Directory.GetFiles(d, "~mn*").Length, 0);
        }
        static void T_SafeFormat()
        {
            Eq("Windows 드라이브", DriveX.NoFormat(Path.GetPathRoot(Environment.SystemDirectory)) != null, true); Eq("앱이 있는 드라이브", DriveX.NoFormat(Path.GetPathRoot(Kit.ExePath)) != null, true); Eq("네트워크", DriveX.NoFormat(@"\\server\x") != null, true); string q = "Q:\\"; if (!Directory.Exists(q)) { Eq("다른 드라이브", DriveX.NoFormat(q) ?? "됨", "됨"); var j = new Job(new JobSpec { Title = "시험", Sources = { q + "a" }, Dest = R }) { State = JobState.Paused }; lock (Jobs.All) Jobs.All.Add(j); try { Eq("작업이 쓰는 드라이브", DriveX.NoFormat(q) != null && DriveX.Working("q:") != null, true); } finally { lock (Jobs.All) Jobs.All.Remove(j); } }
        }
    }
}

// 1.10.0 모양 B "글자 맞춤": 맞출 자리 고르기 · 줄이기 · 움직임의 셈 (그림 없이)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using MapNow.Find;
using NowKit;
using NowKit.UI;
namespace MapNow
{
    static partial class Tests
    {
        static float W10(string s) => s.Length * 10;
        static string At_(string q, string name, QOpt o = null) { var (a, l) = Query.Parse(q, o ?? new QOpt()).Line(name); return a < 0 ? "-" : name.Substring(a, l); }
        static string Word_(string q) { var (a, l) = Query.Parse(q, new QOpt()).Word; return a < 0 ? "-" : q.Substring(a, l); }
        static void T_AlignPick()
        {
            Eq("보통 말", At_("사진", "가족사진 봄.jpg"), "사진"); Eq("첫 말에", At_("봄 사진", "가족사진 봄.jpg"), "봄"); Eq("대소문자", At_("PHOTO", "my photo.txt"), "photo"); Eq("초성", At_("ㅅㅈ", "가족사진 봄.jpg"), "사진"); Eq("자판", At_("tkwls", "가족사진 봄.jpg"), "사진"); Eq("반대 자판", At_("ㅗ디ㅣㅐ", "say hello.txt"), "hello");
            Eq("조건 뒤의 말", At_("ext:jpg size:>1kb 사진", "새 사진.jpg"), "사진"); Eq("조건만", At_("ext:jpg", "새 사진.jpg"), "-"); Eq("뺀 말은 아님", At_("!봄 사진", "가족사진 봄.jpg"), "사진"); Eq("따옴표", At_("\"새 이름\"", "내 새 이름.txt"), "새 이름"); Eq("이거나", At_("없음|사진", "새 사진.jpg"), "사진"); Eq("앞에서", At_("startwith:사", "사진 사.txt"), "사");
            Eq("별표 앞", At_("IMG_*.jpg", "IMG_2041.jpg"), "IMG_"); Eq("별표 뒤", At_("*.pdf", "a.pdf.pdf"), ".pdf"); Eq("별표 뒤는 끝의 것", Query.Parse("*.pdf", new QOpt()).Line("a.pdf.pdf").at, 5); Eq("가운데", At_("*port*", "my report.txt"), "port"); Eq("경로의 끝 조각", At_("사진\\회의", "회의록.hwp"), "회의"); Eq("경로만 맞음", At_("path:사진", "회의록.hwp"), "-"); Eq("정규식", At_("regex:[0-9]+", "ab123c"), "123"); Eq("정규식 방식", At_("[0-9]+", "ab123c", new QOpt { Regex = true }), "123"); Eq("악센트", At_("resume", "résumé.docx"), "résumé"); Eq("낱말 전체", At_("ww:port", "report port.txt"), "port"); Eq("낱말 전체의 자리", Query.Parse("ww:port", new QOpt()).Line("report port.txt").at, 7);
            Eq("길이가 달라지는 이름", At_("bc", "ﬁ e\u0301 abc.txt"), "bc"); Eq("이모지 뒤", At_("사진", "👨‍👩‍👧 사진.png"), "사진"); Eq("빈 말", At_("", "a"), "-");
            Eq("친 글의 자리", string.Join("|", new[] { "사진", "ext:jpg 사진 봄", "\"새 이름\" a", "IMG_*.jpg", "*.pdf", "사진\\회의", "ext:jpg", "", "  photo ", "!a b" }.Select(Word_)), "사진|사진|새 이름|IMG_|.pdf|회의|-|-|photo|b"); var r = new Random(5); string al = "ab ㅅ사진.*?\"<>|!:\\/ext#é😀"; for (int i = 0; i < 4000; i++) { var q = new string(Enumerable.Range(0, r.Next(14)).Select(_ => al[r.Next(al.Length)]).ToArray()); try { var p = Query.Parse(q, new QOpt { Regex = i % 9 == 0 }); var (a, l) = p.Word; if (a >= 0 && (l <= 0 || a + l > q.Length)) Eq("자리가 글 안 " + q, a + "," + l, ""); foreach (var n in new[] { "가족사진 봄.jpg", "a b.ext", "é😀x" }) { var (x, y) = p.Line(n); if (x >= 0 && (y <= 0 || x + y > n.Length)) Eq("자리가 이름 안 " + q, x + "," + y, ""); } } catch (QueryError) { } }
        }
        static void T_AlignPlace()
        {
            var c = Align.Place("가족사진 봄.jpg", 2, 2, 200, 200, W10); Eq("그대로", c.Text + c.Left + "," + c.Full + "," + c.Band + "," + c.Hit, "가족사진 봄.jpg20,20,20,True"); c = Align.Place("아주 길고 긴 이름의 사진 정리.docx", 12, 2, 60, 300, W10); Eq("앞을 줄임", c.Text.StartsWith("…") && c.Left <= 60 && c.Full == 120 && c.Text.Substring(c.At, c.Len) == "사진", true);
            c = Align.Place("사진 " + new string('가', 60) + " 마지막.docx", 0, 2, 60, 200, W10); Eq("끝이 읽힘", c.Text.EndsWith("막.docx") && c.Text.Contains("…") && c.Width <= 200, true); c = Align.Place(new string('a', 80), 3, 60, 60, 200, W10); Eq("맞은 글이 너무 김", c.Band <= 200 && c.Text.EndsWith("…"), true); c = Align.Place("없는 것.txt", -1, 0, 60, 300, W10); Eq("안 맞으면 처음을 선에", c.Hit + "," + c.Left, "False,0"); c = Align.Place("👨‍👩‍👧사진👨‍👩‍👧👨‍👩‍👧👨‍👩‍👧.png", 8, 2, 30, 130, W10); Eq("이모지를 가르지 않음", c.Text.Replace("👨‍👩‍👧", "").All(x => !char.IsSurrogate(x) && x != '\u200D'), true);
            var rt = "صورة photo"; c = Align.Place(rt, 5, 5, 200, 200, W10, (s, a, l) => (0, 50)); Eq("오른쪽에서 쓰는 이름은 보이는 자리로", c.Left + "," + c.Band + "," + c.Text, "0,50," + rt); c = Align.Place(rt, 5, 5, 200, 30, W10, (s, a, l) => (0, 50)); Eq("넘치면 맞추지 않음", c.Hit, false); Eq("경로 줄임", Align.Path("C:\\앨범\\가족\\여름\\2026", 100, W10), "C:\\…\\2026"); Eq("경로 그대로", Align.Path("C:\\a", 120, W10), "C:\\a"); Eq("서버 경로", Align.Path("\\\\nas\\share\\사진\\2026", 100, W10), "\\\\…\\2026");
            var r = new Random(3); string al = "ab가나 .-é😀"; for (int i = 0; i < 3000; i++) { var s = string.Concat(Enumerable.Range(0, r.Next(1, 50)).Select(_ => { int k = r.Next(al.Length - 1); return char.IsSurrogate(al[k]) ? "😀" : al[k].ToString(); })); int a = r.Next(s.Length), l = r.Next(1, s.Length - a + 1); float le = r.Next(0, 300), ri = r.Next(0, 400); var x = Align.Place(s, a, l, le, ri, W10); if (x.Left > le || x.Width - x.Left > ri + 0.1) Eq("칸을 넘음 " + s + " " + a + "," + l + " " + le + "," + ri, x.Text + " " + x.Left + " " + x.Width, ""); if (x.Hit && (x.At < 0 || x.At + x.Len > x.Text.Length)) Eq("자리", 1, 0); }
            Eq("친 글: 말이 선에", Align.Field(80, 100, 300, 300), -80f); Eq("친 글: 커서가 왼쪽 밖", Align.Field(500, 0, 300, 300), -300f); Eq("친 글: 커서가 오른쪽 밖", Align.Field(0, 900, 300, 300), -600f);
        }
        static void T_AlignMove()
        {
            var g = new Glide(100); g.Go(0, 10); Eq("처음 자리", g.Value(10), 100.0); double min = 0, last = 100, jump = 0; for (double t = 10; t < 10.5; t += 0.001) { double v = g.Value(t); min = Math.Min(min, v); jump = Math.Max(jump, Math.Abs(v - last)); last = v; } Eq("살짝 넘어갔다 옴", min < -1 && min > -6, true); Eq("튀지 않음", jump < 2, true); Eq("끝 자리", g.Value(10.42), 0.0); Eq("끝나면 멈춤", g.Moving(10.43), false);
            g = new Glide(0); g.Go(100, 0); double at = g.Value(0.08), sp = (g.Value(0.0801) - g.Value(0.0799)) / 0.0002; g.Go(-50, 0.08); double sp2 = (g.Value(0.0802) - g.Value(0.08)) / 0.0002; Eq("새 목표: 그 자리에서", Math.Abs(g.Value(0.08) - at) < 0.01, true); Eq("새 목표: 그 빠르기에서", Math.Abs(sp - sp2) < Math.Abs(sp) * 0.05, true); g.Go(30, 0.1, 0.05); double b0 = g.Value(0.1), b1 = g.Value(0.12); Eq("기다리는 동안도 가던 길", b0 != b1, true); Eq("끝은 새 목표", g.Value(1), 30.0); for (int i = 0; i < 300; i++) g.Go(i % 7 * 10, 1 + i * 0.01, 0.04); Eq("마구 바꿔도 끝은 마지막 목표", g.Value(10), 299 % 7 * 10.0);
            var f = new Fade(); f.Go(1, 0); Eq("나타남", Math.Round(f.Value(0.1), 3), 0.5); f.Go(0, 0.1); Eq("도중에 되돌림", Math.Round(f.Value(0.2), 3), 0.25);
            Cut C(string s, int a) => Align.Place(s, a, 1, 500, 500, W10); var w = new Flow(); w.Set(new List<(string, object, Cut)> { ("a", null, C("xa", 1)), ("b", null, C("xxb", 2)) }, 0, false); w.SetBand(10, 2, 0, false); Eq("바로", w.Moving(0) + "," + w.Live[1].Anchor(0) + "," + w.Live[1].Left(0), "False,0,-20"); w.Set(new List<(string, object, Cut)> { ("b", null, C("xxb", 0)), ("c", null, C("yyyc", 3)) }, 1, true); Eq("남은 것은 있던 자리에서", w.Live[0].Y.Value(1) + "," + w.Live[0].Left(1), "1,-20"); Eq("사라지는 것", w.Past.Count + "," + w.Past[0].Key, "1,a"); Eq("새것은 옅게", w.Live[1].A.Value(1), 0.0); Eq("움직임", w.Moving(1.1), true); w.Moving(1.25); Eq("0.2초 뒤 치움", w.Past.Count, 0); Eq("끝", w.Moving(1.6) + "," + w.Live[0].Y.Value(1.6) + "," + w.Live[0].Anchor(1.6) + "," + w.Live[1].Anchor(1.6), "False,0,0,0");
            w.Set(new List<(string, object, Cut)>(), 2, true); w.Set(new List<(string, object, Cut)> { ("c", null, C("yyyc", 3)) }, 2.1, true); Eq("사라지다 다시 오면 그 진하기에서", w.Live[0].A.Value(2.1) > 0.4 && w.Live[0].A.Value(2.1) < 0.6, true); w.SetBand(0, 2, 3, false); Eq("빈칸이면 가는 줄", w.Band.To, 2.0); w.SetBand(5, 2, 3, false); Eq("띠는 가장 넓은 것", w.Band.To, 10.0); w.SetOpen(true, 3, true); Eq("열림", w.Open.Value(3.1) > 0.2 && w.Open.Value(4) == 1, true); var sw = Stopwatch.StartNew(); var many = Enumerable.Range(0, 40).Select(i => ("k" + i, (object)null, C("xx" + i, 1))).ToList(); for (int i = 0; i < 500; i++) { w.Set(many, 5 + i * 0.01, true); w.Moving(5 + i * 0.01); } Eq("셈이 가벼움", sw.ElapsedMilliseconds < 400, true);
        }
        static void T_AlignColors()
        {
            foreach (var t in Theme.All) { var (fill, ink) = BandKit.Colors(t); (int, int, int) N(Color c) => (c.R, c.G, c.B); double a = Align.Contrast(N(fill), N(ink)), b = Align.Contrast(N(fill), N(t.Surface)); if (a < 4.5 || b < 2.5) Eq("띠의 대비 " + t.Name, a.ToString("0.0") + " " + b.ToString("0.0"), "4.5 이상"); } Eq("검정과 하양", Math.Round(Align.Contrast((0, 0, 0), (255, 255, 255))), 21.0);
            using (var f = new Font("Segoe UI", 13)) { var w = BandKit.Ruler(f); Eq("재기: 나눠 재도 같음", Math.Abs(w("가족") + w("사진") - w("가족사진")) <= 1, true); var (l, r) = BandKit.Span(f)("abc photo", 4, 5); Eq("Windows 의 글 배치와 같음", Math.Abs(l - w("abc ")) <= 1 && Math.Abs(r - w("abc photo")) <= 1 ? "" : l + "," + r + " / " + w("abc ") + "," + w("abc photo"), ""); (l, r) = BandKit.Span(f)("صورة photo", 5, 5); Eq("오른쪽 글자의 자리", r - l > 20 && Math.Abs(r - l - w("photo")) <= 2 ? "" : l + "," + r + " / " + w("photo"), ""); }
        }
    }
}

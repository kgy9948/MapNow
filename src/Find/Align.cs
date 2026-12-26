// "글자 맞춤" (모양 B) 의 셈: 맞은 글자를 한 세로줄에 세우고, 바뀔 때 미끄러지듯 옮김.
// 그리기 · 창 · Windows 에 기대는 것이 없는 파일 (글 너비는 밖에서 재는 함수를 받음, 시각은 초로 받음) → 다른 화면(리눅스판)에서도 그대로 씀
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MapNow.Find
{
    /// <summary>한 줄의 자리: 무엇을 그리고, 맞춤 선에서 얼마나 왼쪽부터 그리는지</summary>
    public sealed class Cut
    {
        /// <summary>그릴 글 (넘치면 앞 · 뒤를 … 로 줄인 것) 과 그 안에서 맞은 자리</summary>
        public string Text; public int At, Len;
        /// <summary>맞은 글자의 왼쪽 끝까지의 너비: 그리는 글에서 (Left) · 줄이지 않은 이름에서 (Full)</summary>
        public float Left, Full;
        /// <summary>맞은 글자들의 너비 · 그리는 글 전체의 너비</summary>
        public float Band, Width; public bool Hit;
    }

    public static class Align
    {
        public const string Dots = "…";
        /// <summary>글자 단위의 경계들 (이모지 · 붙임 글자를 가르지 않게). 0 과 끝을 포함</summary>
        public static int[] Stops(string s) { var e = StringInfo.ParseCombiningCharacters(s); var l = new List<int>(e.Length + 1); for (int i = 0; i < e.Length; i++) { if (i > 0 && (s[e[i]] == '\u200D' || s[e[i] - 1] == '\u200D' || s[e[i]] >= '\uFE00' && s[e[i]] <= '\uFE0F' || Tone(s, e[i]))) continue; l.Add(e[i]); } l.Add(s.Length); return l.ToArray(); }
        static bool Tone(string s, int i) => i + 1 < s.Length && s[i] == '\uD83C' && s[i + 1] >= '\uDFFB' && s[i + 1] <= '\uDFFF';
        /// <summary>오른쪽에서 왼쪽으로 쓰는 글자가 있는지</summary>
        public static bool Rtl(string s) { foreach (char c in s) if (c >= 0x0590 && c <= 0x08FF || c >= 0xFB1D && c <= 0xFDFF || c >= 0xFE70 && c <= 0xFEFC) return true; return false; }

        /// <summary>이름을 맞춤 선에 세움. left · right = 선 왼쪽 · 오른쪽에 쓸 수 있는 너비. w = 글의 너비, span = 글 안의 [at, at+len) 이 보이는 자리 (오른쪽에서 쓰는 글자용)</summary>
        public static Cut Place(string name, int at, int len, float left, float right, Func<string, float> w, Func<string, int, int, (float l, float r)> span = null)
        {
            left = Math.Max(0, left); right = Math.Max(0, right); bool hit = at >= 0 && len > 0 && at + len <= name.Length; if (hit) { var st = Stops(name); at = st.Last(x => x <= at); int e0 = at + len; e0 = st.First(x => x >= Math.Max(e0, at + 1)); len = e0 - at; }
            if (Rtl(name))
            {
                float all = w(name); if (hit && span != null) { var (a, b) = span(name, at, len); if (a <= left && all - a <= right && b > a) return new Cut { Text = name, At = at, Len = len, Left = a, Full = a, Band = b - a, Width = all, Hit = true }; }
                var tx = End(name, right, w); return new Cut { Text = tx, Width = w(tx) };   // 넘치면 맞추지 않고 이름의 처음부터
            }
            if (!hit) { var tx = Tail(name, right, w); return new Cut { Text = tx, Width = w(tx) }; }
            string front = name.Substring(0, at), mid = name.Substring(at, len), rest = name.Substring(at + len); float full = w(front);
            if (full > left) front = Head(front, left, w); float lw = w(front), bw = w(front + mid) - lw;
            if (bw > right) { mid = End(mid, right, w); rest = ""; bw = w(front + mid) - lw; } else rest = Tail(rest, right - bw, w); var t = front + mid + rest;
            return new Cut { Text = t, At = front.Length, Len = mid.Length, Left = lw, Full = full, Band = bw, Width = w(t), Hit = true };
        }
        /// <summary>앞을 줄임: …긴 이름의 끝</summary>
        public static string Head(string s, float room, Func<string, float> w) { if (s.Length == 0 || w(s) <= room) return s; var st = Stops(s); int lo = 1, hi = st.Length - 1; while (lo < hi) { int m = (lo + hi) / 2; if (w(Dots + s.Substring(st[m])) <= room) hi = m; else lo = m + 1; } var r = Dots + s.Substring(st[lo]); return w(r) <= room ? r : ""; }
        /// <summary>뒤를 줄임: 이름의 처음…</summary>
        public static string End(string s, float room, Func<string, float> w) { if (s.Length == 0 || w(s) <= room) return s; var st = Stops(s); int lo = 0, hi = st.Length - 1; while (lo < hi) { int m = (lo + hi + 1) / 2; if (w(s.Substring(0, st[m]) + Dots) <= room) lo = m; else hi = m - 1; } var r = s.Substring(0, st[lo]) + Dots; return w(r) <= room ? r : ""; }
        /// <summary>가운데를 줄임: 처음…끝.확장자 — 끝이 읽히게</summary>
        public static string Tail(string s, float room, Func<string, float> w)
        {
            if (s.Length == 0 || w(s) <= room) return s; var st = Stops(s); int dot = s.LastIndexOf('.'), keep = dot >= 0 && s.Length - dot <= 9 ? Array.IndexOf(st, dot) : st.Length - 1; if (keep < 0) keep = st.Length - 1; if (w(Dots + s.Substring(st[keep])) > room) return End(s, room, w);
            int k = keep; while (k > 1 && w(s.Substring(st[k - 1])) <= room * 0.42f) k--; if (w(Dots + s.Substring(st[k])) > room) k = keep; var end = s.Substring(st[k]); int lo = 0, hi = k; while (lo < hi) { int m = (lo + hi + 1) / 2; if (w(s.Substring(0, st[m]) + Dots + end) <= room) lo = m; else hi = m - 1; } return s.Substring(0, st[lo]) + Dots + end;
        }
        /// <summary>폴더 경로를 줄임: 드라이브와 마지막 폴더는 남김 (C:\…\사진\2025)</summary>
        public static string Path(string s, float room, Func<string, float> w)
        {
            if (w(s) <= room) return s; var p = s.TrimEnd('\\').Split('\\'); string head = s.StartsWith("\\\\") ? "\\\\" : p[0] + "\\"; for (int k = 2; k < p.Length; k++) { var t = head + Dots + "\\" + string.Join("\\", p, k, p.Length - k); if (w(t) <= room) return t; } return Tail(p[p.Length - 1], room, w);
        }
        /// <summary>친 글을 놓을 자리 (맞춤 선 기준 왼쪽 끝): 맞출 말이 선에 오게, 그러면서 커서가 늘 보이게</summary>
        public static float Field(float before, float caret, float left, float right) { float x = -before; if (x + caret > right) x = right - caret; if (x + caret < -left) x = -left - caret; return x; }

        // ── 색: 0..255 셋 ──
        static double Lum(int r, int g, int b) { double F(int v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); } return 0.2126 * F(r) + 0.7152 * F(g) + 0.0722 * F(b); }
        /// <summary>두 색의 대비 (1 ~ 21)</summary>
        public static double Contrast((int r, int g, int b) a, (int r, int g, int b) b) { double x = Lum(a.r, a.g, a.b), y = Lum(b.r, b.g, b.b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
        /// <summary>띠의 바탕과 글자색: 강조색이 바탕과 잘 나뉘면 그것으로, 아니면 글자색으로. 글자는 4.5 이상으로 읽히는 첫 색</summary>
        public static ((int, int, int) fill, (int, int, int) ink) Colors((int, int, int) surface, (int, int, int) text, (int, int, int) accent, (int, int, int) accentText)
        {
            var fill = Contrast(accent, surface) >= 2.6 ? accent : text; var c = new[] { accentText, surface, text, (0, 0, 0), (255, 255, 255) }; foreach (var x in c) if (Contrast(x, fill) >= 4.5) return (fill, x); return (fill, c.OrderByDescending(x => Contrast(x, fill)).First());
        }
    }

    /// <summary>한 값의 움직임: 살짝 넘어갔다 멈추는 용수철. 움직이는 중에 새 목표를 주면 그 자리 · 그 빠르기에서 이어짐</summary>
    public sealed class Glide
    {
        public const double Time = 0.42; const double Damp = 14, Freq = 12.8; double _from, _to, _v, _at; bool _run; Glide _was;
        public Glide(double x = 0) { _from = _to = x; }
        public double To => _to; public void Jump(double x) { _from = _to = x; _run = false; _was = null; }
        public void Go(double to, double now, double delay = 0)
        {
            if (to == _to) return; Glide on = this; if (_was != null && now < _at) on = _was; var old = on.Copy(); double at = now + Math.Max(0, delay); _from = old.Value(at); _v = old.Speed(at); _was = delay > 0 && old.Moving(now) ? old : null; _to = to; _at = at; _run = true;
        }
        Glide Copy() => new Glide { _from = _from, _to = _to, _v = _v, _at = _at, _run = _run };
        public bool Moving(double now) => _run && now < _at + Time;
        public double Value(double t)
        {
            if (!_run) return _to; if (t < _at) return _was != null ? _was.Value(t) : _from; double u = t - _at; if (u >= Time) return _to; double a = _from - _to, b = (_v + Damp * a) / Freq, k = u / Time, end = k < 0.7 ? 1 : 1 - Ease((k - 0.7) / 0.3); return _to + Math.Exp(-Damp * u) * (a * Math.Cos(Freq * u) + b * Math.Sin(Freq * u)) * end;
        }
        double Speed(double t) => _run && t >= _at && t < _at + Time ? (Value(t + 1e-4) - Value(t)) / 1e-4 : 0;
        public static double Ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }
    }
    /// <summary>나타남 · 사라짐: 0.2초 동안 고르게</summary>
    public sealed class Fade
    {
        public const double Time = 0.2; double _from, _to, _at; bool _run; public Fade(double x = 0) { _from = _to = x; } public double To => _to; public void Jump(double x) { _from = _to = x; _run = false; }
        public void Go(double to, double now, double delay = 0) { if (to == _to) return; _from = Value(now); _to = to; _at = now + delay; _run = true; } public bool Moving(double now) => _run && now < _at + Time; public double Value(double t) => !_run || t >= _at + Time ? _to : t <= _at ? _from : _from + (_to - _from) * (t - _at) / Time;
    }

    /// <summary>한 줄의 움직임. 자리는 맞춤 선에서의 거리(가로)와 줄 번호(세로)라 크기를 모름</summary>
    public sealed class Lane
    {
        public string Key; public object Tag; public Cut C; public bool Gone; /// <summary>줄이지 않은 이름의 처음이 있을 자리 · 줄 번호 · 진하기 · 띠가 덮는 정도</summary>
        public readonly Glide X = new Glide(), Y = new Glide(); public readonly Fade A = new Fade(), Band = new Fade();
        /// <summary>맞은 글자의 왼쪽 끝 (다 옮기면 0) · 글을 그릴 왼쪽 끝</summary>
        public double Anchor(double t) => X.Value(t) + C.Full; public double Left(double t) => Anchor(t) - C.Left; public bool Moving(double t) => X.Moving(t) || Y.Moving(t) || A.Moving(t) || Band.Moving(t);
    }

    /// <summary>목록 전체의 움직임: 줄들 · 띠의 너비와 길이 · 자세히 보기로 열린 정도</summary>
    public sealed class Flow
    {
        public const double Step = 0.013; /// <summary>새 줄이 옆에서 미끄러져 오는 가장 먼 거리</summary>
        public double Reach = 160; public readonly List<Lane> Live = new List<Lane>(), Past = new List<Lane>(); public readonly Glide Band = new Glide(), Tall = new Glide(), Open = new Glide();
        /// <summary>새 목록. move = false 면 모두 제자리에 바로</summary>
        public void Set(IList<(string key, object tag, Cut c)> rows, double now, bool move, bool slideY = true)
        {
            var was = new Dictionary<string, Lane>(); foreach (var l in Past) was[l.Key] = l; foreach (var l in Live) was[l.Key] = l; Live.Clear(); int i = 0; foreach (var (key, tag, c) in rows)
            {
                double d = Math.Min(i, 11) * Step; if (!was.TryGetValue(key, out var l)) { l = new Lane { Key = key, C = c }; l.X.Jump(-Math.Max(0, c.Full - Reach)); l.Y.Jump(i); l.Band.Jump(c.Hit ? 1 : 0); } else was.Remove(key);
                l.Tag = tag; l.C = c; l.Gone = false; if (move) { l.X.Go(-c.Full, now, d); if (slideY) l.Y.Go(i, now, d); else l.Y.Jump(i); l.A.Go(1, now, l.A.To == 1 ? 0 : d); l.Band.Go(c.Hit ? 1 : 0, now); } else Still(l, i); Live.Add(l); i++;
            }
            Past.Clear(); if (move) foreach (var l in was.Values) { if (!l.Gone) { l.Gone = true; l.A.Go(0, now); } if (l.A.Moving(now)) Past.Add(l); } if (move) Tall.Go(rows.Count, now); else Tall.Jump(rows.Count);
        }
        static void Still(Lane l, int i) { l.X.Jump(-l.C.Full); l.Y.Jump(i); l.A.Jump(1); l.Band.Jump(l.C.Hit ? 1 : 0); }
        /// <summary>띠의 너비: 친 말과 보이는 맞은 글자 가운데 가장 넓은 것 (빈칸이면 caret)</summary>
        public void SetBand(double typed, double caret, double now, bool move) { double w = Math.Max(caret, typed); if (typed > 0) foreach (var l in Live) if (l.C.Hit) w = Math.Max(w, l.C.Band); if (move) Band.Go(w, now); else Band.Jump(w); }
        public void SetOpen(bool on, double now, bool move) { if (move) Open.Go(on ? 1 : 0, now); else Open.Jump(on ? 1 : 0); }
        /// <summary>끝난 것을 치우고, 아직 움직이는 것이 있는지</summary>
        public bool Moving(double now) { Past.RemoveAll(l => !l.A.Moving(now)); return Past.Count > 0 || Band.Moving(now) || Tall.Moving(now) || Open.Moving(now) || Live.Any(l => l.Moving(now)); }
        /// <summary>모두 끝난 자리로</summary>
        public void Rest() { Past.Clear(); for (int i = 0; i < Live.Count; i++) Still(Live[i], i); Band.Jump(Band.To); Tall.Jump(Tall.To); Open.Jump(Open.To); }
    }
}

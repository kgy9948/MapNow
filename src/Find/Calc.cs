// 찾기 막대의 셈 (화면에 기대지 않는 파일: 리눅스판도 함께 씀)
using System;
using System.Globalization;
using System.Linq;

namespace MapNow.Find
{
    /// <summary>간단한 셈: + - * / % ^ ( ) · 소수 · sqrt 같은 함수 · 100의 15%</summary>
    public static class Calc
    {
        public static string Try(string s)
        {
            if (s.Length < 2 || s.Length > 200 || !s.Any(char.IsDigit) || !s.Any(c => "+-*/^%×÷(".IndexOf(c) >= 0)) return null; if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^\s*-?[\d.,]+\s*$|^\d{4}[-/.]\d{1,2}([-/.]\d{1,2})?$|^0\d*(-\d+)+$|^\d+(-\d{3,})+$")) return null;
            try { var p = new P { S = s.Replace(",", "").Replace("×", "*").Replace("÷", "/").Replace(" ", "").TrimEnd('=').ToLowerInvariant() }; double v = p.Sum(); if (p.I != p.S.Length || double.IsNaN(v) || double.IsInfinity(v)) return null; if (Math.Abs(v) < 1e15 && Math.Abs(v - Math.Round(v)) < 1e-9 * Math.Max(1, Math.Abs(v))) return Math.Round(v).ToString("0", CultureInfo.InvariantCulture); return v.ToString("G12", CultureInfo.InvariantCulture); } catch (FormatException) { return null; }
        }
        sealed class P
        {
            public string S; public int I; int _d; char C => I < S.Length ? S[I] : '\0'; public double Sum() { if (++_d > 100) throw new FormatException(); double v = Mul(); while (C == '+' || C == '-') { char o = S[I++]; double r = Mul(); if (I > 0 && S[I - 1] == '%' && _pct) { r = v * r; } v = o == '+' ? v + r : v - r; } _d--; return v; } bool _pct;
            double Mul() { double v = Pow(); while (C == '*' || C == '/' || C == '(') { char o = C; if (o != '(') I++; double r = Pow(); v = o == '/' ? v / r : v * r; } return v; } double Pow() { double v = Un(); if (C == '^') { I++; v = Math.Pow(v, Pow()); } return v; } double Un() { if (++_d > 100) throw new FormatException(); try { if (C == '-') { I++; return -Pow(); } if (C == '+') { I++; return Pow(); } double v = Atom(); _pct = false; while (C == '%') { char n = I + 1 < S.Length ? S[I + 1] : '\0'; if (char.IsDigit(n) || n == '(') { I++; double r = Un(); return v % r; } I++; v /= 100; _pct = true; } return v; } finally { _d--; } }
            double Atom() { if (C == '(') { I++; double v = Sum(); if (C == ')') I++; else if (I < S.Length) throw new FormatException(); return v; } int a = I; while (char.IsLetter(C)) I++; if (I > a) { var f = S.Substring(a, I - a); if (f == "pi" || f == "π") return Math.PI; if (f == "e") return Math.E; if (C != '(') throw new FormatException(); double x = Atom(); switch (f) { case "sqrt": return Math.Sqrt(x); case "sin": return Math.Sin(x); case "cos": return Math.Cos(x); case "tan": return Math.Tan(x); case "log": return Math.Log10(x); case "ln": return Math.Log(x); case "abs": return Math.Abs(x); case "round": return Math.Round(x); default: throw new FormatException(); } } while (char.IsDigit(C) || C == '.') I++; if (I == a) throw new FormatException(); return double.Parse(S.Substring(a, I - a), CultureInfo.InvariantCulture); }
        }
    }
}

// 한글(hwp 5) · rtf 의 글을 직접 꺼냄: 한컴오피스나 Windows 거르개가 없어도 content: 로 찾을 수 있게. 읽기만 하고, 깨진 파일은 '글 없음'
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace MapNow.Find
{
#if !LINUX
    public static class Hwp
    {
        [ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface IStorage { [PreserveSig] int CreateStream([MarshalAs(UnmanagedType.LPWStr)] string n, int mode, int a, int b, out IStream s); [PreserveSig] int OpenStream([MarshalAs(UnmanagedType.LPWStr)] string n, IntPtr r, int mode, int r2, out IStream s); [PreserveSig] int CreateStorage([MarshalAs(UnmanagedType.LPWStr)] string n, int mode, int a, int b, out IStorage s); [PreserveSig] int OpenStorage([MarshalAs(UnmanagedType.LPWStr)] string n, IntPtr p, int mode, IntPtr ex, int r, out IStorage s); }
        [DllImport("ole32.dll", CharSet = CharSet.Unicode)] static extern int StgOpenStorageEx(string p, int mode, int fmt, int attr, IntPtr o, IntPtr r, ref Guid g, [MarshalAs(UnmanagedType.Interface)] out IStorage s); const int Mode = 0x20 /*DENY_WRITE*/, One = 0x10 /*EXCLUSIVE*/;
        static byte[] All(IStorage s, string n, int max) { if (s.OpenStream(n, IntPtr.Zero, One, 0, out var st) != 0) return null; try { st.Stat(out var i, 1); if (i.cbSize <= 0 || i.cbSize > max) return null; var b = new byte[i.cbSize]; var got = Marshal.AllocHGlobal(4); try { st.Read(b, b.Length, got); return Marshal.ReadInt32(got) == b.Length ? b : null; } finally { Marshal.FreeHGlobal(got); } } finally { Marshal.FinalReleaseComObject(st); } }
        public static string Read(string path)
        {
            var g = typeof(IStorage).GUID; if (StgOpenStorageEx(path, Mode, 0, 0, IntPtr.Zero, IntPtr.Zero, ref g, out var s) != 0) return null; IStorage body = null; try
            {
                var h = All(s, "FileHeader", 4096); if (h == null || h.Length < 40 || Encoding.ASCII.GetString(h, 0, 17) != "HWP Document File") return null; int fl = BitConverter.ToInt32(h, 36); if ((fl & 2) != 0) return null;   // 암호
                var o = new StringBuilder(); if ((fl & 4) == 0 && s.OpenStorage("BodyText", IntPtr.Zero, One, IntPtr.Zero, 0, out body) == 0) for (int i = 0; i < 1000 && o.Length < 32 << 20; i++) { var b = All(body, "Section" + i, 256 << 20); if (b == null) break; if ((fl & 1) != 0) b = Inflate(b); Section(b, o); } if (o.Length == 0) { var p = All(s, "PrvText", 1 << 20); if (p != null) o.Append(Encoding.Unicode.GetString(p)); } return o.ToString();
            }
            finally { if (body != null) Marshal.FinalReleaseComObject(body); Marshal.FinalReleaseComObject(s); }
        }
        static byte[] Inflate(byte[] b) { using (var d = new DeflateStream(new MemoryStream(b), CompressionMode.Decompress)) using (var m = new MemoryStream()) { var buf = new byte[65536]; int n; while (m.Length < 128 << 20 && (n = d.Read(buf, 0, buf.Length)) > 0) m.Write(buf, 0, n); return m.ToArray(); } }
        /// <summary>기록들 가운데 문단 글(67)만. 표 · 그림 같은 조절 글자는 8칸을 차지하므로 건너뜀</summary>
        internal static void Section(byte[] b, StringBuilder o)
        {
            int at = 0; while (at + 4 <= b.Length) { uint h = BitConverter.ToUInt32(b, at); at += 4; int tag = (int)(h & 0x3FF); long n = h >> 20; if (n == 0xFFF) { if (at + 4 > b.Length) return; n = BitConverter.ToUInt32(b, at); at += 4; } if (n > b.Length - at) return; if (tag == 67) { for (int i = at; i + 1 < at + n; i += 2) { char c = (char)(b[i] | b[i + 1] << 8); if (c >= 32) { o.Append(c); continue; } if (c == 9) o.Append('\t'); else if (c == 10 || c == 13) o.Append('\n'); if (c != 0 && c != 10 && c != 13 && !(c >= 24 && c <= 31)) i += 14; } } at += (int)n; }
        }
    }

#endif
    public static class Rtf
    {
        static readonly HashSet<string> Skip = new HashSet<string> { "fonttbl", "colortbl", "stylesheet", "info", "pict", "object", "themedata", "datastore", "header", "footer", "listtable", "listoverridetable", "rsidtbl", "generator", "latentstyles", "xmlnstbl", "mmathPr", "fldinst" };
        public static string Read(byte[] b)
        {
            if (b.Length < 6 || Encoding.ASCII.GetString(b, 0, 5) != "{\\rtf") return null; var enc = Encoding.Default; var o = new StringBuilder(); var raw = new List<byte>(); int depth = 0, skip = int.MaxValue, uc = 1, drop = 0; void Flush() { if (raw.Count > 0) { o.Append(enc.GetString(raw.ToArray())); raw.Clear(); } }
            for (int i = 0; i < b.Length; i++)
            {
                char c = (char)b[i]; if (c == '{') { Flush(); depth++; continue; } if (c == '}') { Flush(); if (depth == skip) skip = int.MaxValue; depth--; continue; } bool mute = depth >= skip; if (c == '\r' || c == '\n') continue; if (c != '\\') { if (drop > 0) { drop--; continue; } if (!mute) raw.Add(b[i]); continue; } if (++i >= b.Length) break; c = (char)b[i];
                if (c == '\'') { if (i + 2 < b.Length && byte.TryParse("" + (char)b[i + 1] + (char)b[i + 2], System.Globalization.NumberStyles.HexNumber, null, out var x)) { if (drop > 0) drop--; else if (!mute) raw.Add(x); } i += 2; continue; } if (!char.IsLetter(c)) { if (c == '*') { if (skip == int.MaxValue) skip = depth; } else if (!mute) { if (c == '~') raw.Add(32); else if (c == '\\' || c == '{' || c == '}') raw.Add(b[i]); } continue; }
                int a = i; while (i < b.Length && char.IsLetter((char)b[i]) && b[i] < 128) i++; var w = Encoding.ASCII.GetString(b, a, i - a); int s = i; if (i < b.Length && b[i] == '-') i++; while (i < b.Length && b[i] >= '0' && b[i] <= '9') i++; int.TryParse(Encoding.ASCII.GetString(b, s, i - s), out int v); if (!(i < b.Length && b[i] == ' ')) i--; if (Skip.Contains(w)) { if (skip == int.MaxValue) skip = depth; continue; }
                switch (w) { case "ansicpg": try { enc = Encoding.GetEncoding(v); } catch { } break; case "uc": uc = v; break; case "u": Flush(); if (!mute) o.Append((char)(ushort)v); drop = uc; break; case "par": case "line": case "sect": case "row": Flush(); if (!mute) o.Append('\n'); break; case "tab": case "cell": Flush(); if (!mute) o.Append('\t'); break; }
            }
            Flush(); return o.ToString();
        }
    }
}

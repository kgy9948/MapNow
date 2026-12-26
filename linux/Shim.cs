// ../src/Find 의 찾기 코드가 부르는 Windows 쪽 이름들의 리눅스판 (꼭 쓰는 것만)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NowKit;

namespace MapNow
{
    static class DevShot { public static bool On => Shot.On; }
    static class Device { public static string Leaf(string p) { var n = Path.GetFileName(Nix.NoSlash(p)); return n.Length > 0 ? n : p; } }
    static class Cloud { public static bool Online(string p) => false; }
    static class Native
    {
        public struct Info { public uint Attr, SizeHigh, SizeLow; } public const uint A_OFFLINE = 0x1000; public static string L(string p) => p;
        public static bool Stat(string p, out Info i) { i = default; if (Nix.Stat(p, true) is not { } s) return false; i = new Info { Attr = s.IsDir ? 0x10u : s.IsReg ? 0u : A_OFFLINE, SizeHigh = (uint)(s.Size >> 32), SizeLow = (uint)s.Size }; return true; }   // 파이프 · 장치는 열지 않음
    }
    public sealed class VItem { public string Name; public static string ExtOf(string n) { int i = n.LastIndexOf('.'); return i <= 0 || i == n.Length - 1 ? "" : n.Substring(i + 1).ToLowerInvariant(); } }
    static class Icons
    {
        static readonly (string ext, string name)[] K = { ("jpg jpeg png gif webp heic heif avif bmp tif tiff svg ico raw cr2 nef arw dng", "그림"), ("mp4 mkv avi mov webm wmv m4v mpg mpeg flv", "영상"), ("mp3 flac wav m4a ogg opus aac wma mid", "소리"), ("zip 7z rar tar gz bz2 xz zst tgz txz cab iso lzh alz egg", "압축 파일"), ("txt md log csv tsv ini conf cfg json xml yaml yml toml", "글"), ("doc docx odt rtf hwp hwpx pages", "문서"), ("xls xlsx ods", "표"), ("ppt pptx odp key", "발표"), ("pdf", "PDF"), ("html htm url webloc", "웹 문서"), ("c h cpp hpp cs java js ts py rs go rb php sh bash zsh lua swift kt css scss sql", "코드"), ("exe msi appimage deb rpm run apk jar", "프로그램"), ("ttf otf woff woff2", "글꼴"), ("so a o dll", "라이브러리") };
        static readonly Dictionary<string, string> M = K.SelectMany(k => k.ext.Split(' ').Select(e => (e, k.name))).ToDictionary(x => x.e, x => x.name);
        public static string TypeName(VItem v) => Type(VItem.ExtOf(v.Name)); public static string Type(string ext) => M.TryGetValue(ext, out var n) ? n : ext.Length > 0 ? ext.ToUpperInvariant() : "파일";
        public static string Of(string name, bool dir, bool link) => dir ? "folder" : link ? "link" : Type(VItem.ExtOf(name)) switch { "그림" => "image", "영상" => "video", "소리" => "music", "압축 파일" => "archive", _ => "file" };
    }
    static class TextTool
    {
        public static bool Binary(byte[] b, int n) { if (n >= 2 && (b[0] == 0xFF && b[1] == 0xFE || b[0] == 0xFE && b[1] == 0xFF)) return false; for (int i = 0; i < n; i++) if (b[i] == 0) return true; return false; }
        static TextTool() { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); }
        public static (string Text, Encoding Enc) Decode(byte[] b)
        {
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return (Encoding.Unicode.GetString(b, 2, b.Length - 2), Encoding.Unicode); if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return (Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2), Encoding.BigEndianUnicode); int k = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
            try { return (new UTF8Encoding(false, true).GetString(b, k, b.Length - k), Encoding.UTF8); } catch (ArgumentException) { } var ko = Encoding.GetEncoding(949); return (ko.GetString(b), ko);
        }
    }
    /// <summary>파일 안의 정보: 리눅스에서는 그림 크기만 (파일 머리만 읽음)</summary>
    public static class Props
    {
        public sealed class Def { public string Id, Title; public string[] For; }
        static readonly string[] Img = { "png", "jpg", "jpeg", "gif", "bmp", "webp" }, None = { "\u0001" };
        public static readonly Def[] All = new[] { "dim", "width", "height" }.Select(i => new Def { Id = i, For = Img }).Concat(new[] { "taken", "dur", "frame", "frameh", "bitrate", "mtitle", "artist", "album", "track", "genre", "year", "author", "pages", "tags", "rating", "comment", "camera" }.Select(i => new Def { Id = i, For = None })).ToArray();
        public static Dictionary<string, object> Read(string path, IEnumerable<Def> want) { var r = new Dictionary<string, object>(); if (Size(path) is { } s) { r["width"] = (long)s.w; r["height"] = (long)s.h; r["dim"] = s.w + " x " + s.h; } return r; }
        public static (int w, int h)? Size(string path)
        {
            try
            {
                using var f = File.OpenRead(path); var b = new byte[32]; int n = f.ReadAtLeast(b, 32, false); if (n < 26) return null; int B2(int i) => b[i] << 8 | b[i + 1]; int L2(int i) => b[i] | b[i + 1] << 8;
                if (b[0] == 0x89 && b[1] == 'P') return (B2(16) << 16 | B2(18), B2(20) << 16 | B2(22)); if (b[0] == 'G' && b[1] == 'I') return (L2(6), L2(8)); if (b[0] == 'B' && b[1] == 'M') return (L2(18) | L2(20) << 16, Math.Abs(L2(22) | L2(24) << 16));
                if (b[0] == 'R' && b[8] == 'W' && b[12] == 'V' && b[13] == 'P') { if (b[15] == 'X') return (1 + (b[24] | b[25] << 8 | b[26] << 16), 1 + (b[27] | b[28] << 8 | b[29] << 16)); if (b[15] == 'L') { int v = b[21] | b[22] << 8 | b[23] << 16 | b[24] << 24; return ((v & 0x3FFF) + 1, (v >> 14 & 0x3FFF) + 1); } return (L2(26) & 0x3FFF, L2(28) & 0x3FFF); }
                if (b[0] != 0xFF || b[1] != 0xD8) return null; long at = 2; var h = new byte[9]; for (int i = 0; i < 200; i++) { f.Position = at; if (f.ReadAtLeast(h, 9, false) < 9 || h[0] != 0xFF) return null; int m = h[1]; if (m >= 0xC0 && m <= 0xCF && m != 0xC4 && m != 0xC8 && m != 0xCC) return (h[7] << 8 | h[8], h[5] << 8 | h[6]); at += 2 + (h[2] << 8 | h[3]); } return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }
    }
}

namespace MapNow.Find
{
    /// <summary>NTFS 의 파일 기록 (리눅스에서는 쓰지 않음, Index.cs 가 모양만 앎)</summary>
    public sealed class FileRec { public uint Rec, Attr; public bool Gone, Dir; public long Size, Created, Written; public readonly List<(uint parent, string name)> Names = new(); }
    static class FilterText { public static readonly string[] Exts = { }; public static string Read(string p) => null; }
    static class Hwp { public static string Read(string p) => null; }
    /// <summary>큰 배열의 자리만 잡아 두고 쓰는 만큼만 메모리로 (Windows 의 VirtualAlloc 과 같은 모양)</summary>
    static class Vm
    {
        [DllImport("libc", SetLastError = true)] static extern IntPtr mmap(IntPtr a, UIntPtr n, int prot, int flags, int fd, IntPtr off); [DllImport("libc", SetLastError = true)] static extern int mprotect(IntPtr a, UIntPtr n, int prot); [DllImport("libc", SetLastError = true)] static extern int munmap(IntPtr a, UIntPtr n);
        static readonly Dictionary<IntPtr, UIntPtr> _len = new();
        public static IntPtr VirtualAlloc(IntPtr a, UIntPtr n, uint type, uint prot)
        {
            if (type == 0x2000) { var p = mmap(IntPtr.Zero, n, 0, 0x4022 /*PRIVATE|ANON|NORESERVE*/, -1, IntPtr.Zero); if (p == new IntPtr(-1)) return IntPtr.Zero; lock (_len) _len[p] = n; return p; }
            ulong len = ((ulong)n + 0xFFFF) & ~0xFFFFUL; lock (_len) if (_len.TryGetValue(a, out var max) && len > (((ulong)max + 4095) & ~4095UL)) len = ((ulong)max + 4095) & ~4095UL; return mprotect(a, (UIntPtr)len, 3) == 0 ? a : IntPtr.Zero;
        }
        public static bool VirtualFree(IntPtr a, UIntPtr n, uint type) { UIntPtr len; lock (_len) if (!_len.Remove(a, out len)) return false; return munmap(a, len) == 0; }
    }
}

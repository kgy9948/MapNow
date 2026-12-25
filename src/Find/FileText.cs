// content: — 파일 안의 글에서 찾기. 글 파일은 인코딩을 알아보고, 문서(docx · xlsx · pptx · hwpx · odt · epub)는 안의 XML 에서 글만
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MapNow.Find
{
    public static class FileText
    {
        public const long Max = 64L << 20; /// <summary>온라인에만 있어 안을 보지 않은 수 (찾기를 새로 할 때 0)</summary>
        public static int Away;
        static readonly string[] Zip = { "docx", "docm", "xlsx", "xlsm", "pptx", "pptm", "hwpx", "odt", "ods", "odp", "epub" };
        static readonly string[] Skip = { "exe", "dll", "sys", "zip", "7z", "rar", "gz", "iso", "msi", "cab", "jpg", "jpeg", "png", "gif", "webp", "heic", "bmp", "mp4", "mkv", "avi", "mov", "webm", "mp3", "flac", "wav", "m4a", "ogg", "vhd", "vhdx", "pak", "bin", "dat", "db" };
        public static Func<string, bool> Matcher(string what, QOpt o)
        {
            if (o.Regex) { Regex r; try { r = new Regex(what, RegexOptions.CultureInvariant | RegexOptions.Multiline | (o.Case ? 0 : RegexOptions.IgnoreCase), TimeSpan.FromSeconds(2)); } catch (ArgumentException ex) { throw new QueryError(ex.Message); } return p => { try { var t = Read(p); return t != null && r.IsMatch(t); } catch (RegexMatchTimeoutException) { return false; } }; }
            var cmp = o.Case ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase; var w = what.Normalize(); return p => { var t = Read(p); return t != null && t.IndexOf(w, cmp) >= 0; };
        }
        /// <summary>파일의 글 (글이 아니거나 읽을 수 없으면 null). 클라우드에만 있는 파일은 내려받지 않음</summary>
        public static string Read(string path)
        {
            try
            {
                if (path.Length == 0 || !Native.Stat(path, out var d) || (d.Attr & (0x400000 | 0x40000 | Native.A_OFFLINE)) != 0) { if (path.Length > 0 && Cloud.Online(path)) System.Threading.Interlocked.Increment(ref Away); return null; } long n = ((long)d.SizeHigh << 32) | d.SizeLow; if (n == 0 || n > Max) return null; var ext = VItem.ExtOf(Path.GetFileName(path)); if (Array.IndexOf(Skip, ext) >= 0) return null; if (Array.IndexOf(Zip, ext) >= 0) return Doc(path); if (ext == "hwp") return Hwp.Read(path) ?? FilterText.Read(path); if (ext == "rtf") return Rtf.Read(File.ReadAllBytes(path)); if (Array.IndexOf(FilterText.Exts, ext) >= 0) return FilterText.Read(path);
                using (var f = new FileStream(Native.L(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16)) { var h = new byte[(int)Math.Min(8000, n)]; int k = f.Read(h, 0, h.Length); if (TextTool.Binary(h, k)) return null; var b = new byte[(int)n]; Buffer.BlockCopy(h, 0, b, 0, k); int at = k; while (at < b.Length && (k = f.Read(b, at, b.Length - at)) > 0) at += k; if (at < b.Length) Array.Resize(ref b, at); return TextTool.Decode(b).Text; }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is ArgumentException || ex is NotSupportedException || ex is System.Runtime.InteropServices.COMException) { return null; }
        }
        static string Doc(string path)
        {
            using (var f = new FileStream(Native.L(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var z = new ZipArchive(f, ZipArchiveMode.Read))
            {
                var b = new StringBuilder(); long left = Max; foreach (var e in z.Entries) { var n = e.FullName.ToLowerInvariant(); if (!(n.EndsWith(".xml") || n.EndsWith(".xhtml") || n.EndsWith(".html")) || n.Contains("theme") || n.Contains("style") || n.Contains("setting") || n.StartsWith("docprops")) continue; if (e.Length > left) continue; left -= e.Length; using (var r = new StreamReader(e.Open(), Encoding.UTF8)) b.Append(Regex.Replace(Regex.Replace(r.ReadToEnd(), @"</(w:p|a:p|hp:p|text:p|p|si|row|div|h\d)>", "\n"), "<[^>]*>", "")).Append('\n'); }
                return System.Net.WebUtility.HtmlDecode(b.ToString());
            }
        }
    }
}

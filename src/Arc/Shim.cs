// ZipNow 압축 엔진(src/Arc: Zip · Tar · Archive · Rar)을 그대로 쓰기 위한 작은 조각 — 원본: github.com/kgy9948/ZipNow
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

namespace ZipNow
{
    public sealed class Excl
    {
        readonly List<Regex> _name = new List<Regex>(), _path = new List<Regex>();
        public readonly List<string> Raw = new List<string>();

        public static Excl Parse(IEnumerable<string> patterns)
        {
            var e = new Excl();
            foreach (var p0 in patterns ?? Enumerable.Empty<string>())
                foreach (var p1 in (p0 ?? "").Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string p = p1.Trim().Replace('\\', '/').Trim('/');
                    if (p.Length == 0) continue;
                    e.Raw.Add(p);
                    string rx = Regex.Escape(p).Replace(@"\*", "[^/]*").Replace(@"\?", "[^/]");
                    if (p.Contains("/")) e._path.Add(new Regex("^(.*/)?" + rx + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
                    else e._name.Add(new Regex("^" + rx + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
                }
            return e.Raw.Count > 0 ? e : null;
        }
        public static Excl Parse(string text) => Parse(new[] { text });

        /// <summary>rel: '/' 로 구분한 상대 경로 (폴더는 끝 '/' 있어도 됨)</summary>
        public bool Skip(string rel)
        {
            rel = rel.TrimEnd('/');
            int i = rel.LastIndexOf('/');
            string leaf = i < 0 ? rel : rel.Substring(i + 1);
            foreach (var r in _name) if (r.IsMatch(leaf)) return true;
            foreach (var r in _path) if (r.IsMatch(rel)) return true;
            return false;
        }
    }

    /// <summary>ZipNow 의 실험실 자리 (MapNow 에서는 늘 꺼짐)</summary>
    static class Labs
    {
        public static bool On(string id) => false;
        public static bool LooksPacked(string path)
        {
            try
            {
                var buf = new byte[128 << 10];
                int n = 0, r;
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
                    while (n < buf.Length && (r = f.Read(buf, n, buf.Length - n)) > 0) n += r;
                if (n < 4096) return false;
                using (var ms = new MemoryStream(n))
                {
                    using (var z = new DeflateStream(ms, CompressionLevel.Fastest, true)) z.Write(buf, 0, n);
                    return ms.Length >= n * 0.98;
                }
            }
            catch { return false; }
        }
    }
}

// 색인 파일의 덩어리 압축: Windows 의 XPRESS (cabinet.dll) 로 1 MB 씩 여러 스레드에서. 쓸 수 없으면 그대로 저장
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace MapNow.Find
{
    static unsafe class Pack
    {
        const int B = 1 << 20, Alg = 3 /*XPRESS*/ | 1 << 29 /*RAW*/;
        [DllImport("cabinet.dll", SetLastError = true)] static extern bool CreateCompressor(int alg, IntPtr a, out IntPtr h);
        [DllImport("cabinet.dll", SetLastError = true)] static extern bool CreateDecompressor(int alg, IntPtr a, out IntPtr h);
        [DllImport("cabinet.dll", SetLastError = true)] static extern bool Compress(IntPtr h, byte* s, UIntPtr n, byte* d, UIntPtr cap, out UIntPtr got);
        [DllImport("cabinet.dll", SetLastError = true)] static extern bool Decompress(IntPtr h, byte* s, UIntPtr n, byte* d, UIntPtr cap, out UIntPtr got);
        [DllImport("cabinet.dll")] static extern bool CloseCompressor(IntPtr h); [DllImport("cabinet.dll")] static extern bool CloseDecompressor(IntPtr h);

        public static void Write(Stream s, byte* p, long len)
        {
            int n = (int)((len + B - 1) / B); var hd = new byte[8]; int batch = Math.Max(4, Par.Threads * 2);
            for (int k = 0; k < n; k += batch)
            {
                int m = Math.Min(batch, n - k); var o = new byte[m][]; int k0 = k; Parallel.For(0, m, new ParallelOptions { MaxDegreeOfParallelism = Par.Threads }, i => o[i] = One(p + (long)(k0 + i) * B, (int)Math.Min(B, len - (long)(k0 + i) * B)));
                foreach (var b in o) { hd[0] = (byte)b.Length; hd[1] = (byte)(b.Length >> 8); hd[2] = (byte)(b.Length >> 16); hd[3] = (byte)(b.Length >> 24); s.Write(hd, 0, 4); s.Write(b, 0, b.Length); }
            }
        }
        static byte[] One(byte* p, int n)
        {
            var o = new byte[n]; try { if (CreateCompressor(Alg, IntPtr.Zero, out var h)) try { fixed (byte* d = o) if (n > 64 && Compress(h, p, (UIntPtr)(uint)n, d, (UIntPtr)(uint)(n - 1), out var got) && (int)got < n) { Array.Resize(ref o, (int)got); return o; } } finally { CloseCompressor(h); } } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            Marshal.Copy((IntPtr)p, o, 0, n); return o;
        }
        public static void Read(Stream s, byte* p, long len)
        {
            int n = (int)((len + B - 1) / B), batch = Math.Max(4, Par.Threads * 2); var hd = new byte[4];
            for (int k = 0; k < n; k += batch)
            {
                int m = Math.Min(batch, n - k), k0 = k; var o = new byte[m][]; for (int i = 0; i < m; i++) { Full(s, hd, 4); int c = BitConverter.ToInt32(hd, 0); if (c <= 0 || c > B) throw new InvalidDataException(); o[i] = new byte[c]; Full(s, o[i], c); }
                bool bad = false; Parallel.For(0, m, new ParallelOptions { MaxDegreeOfParallelism = Par.Threads }, i =>
                {
                    long at = (long)(k0 + i) * B; int want = (int)Math.Min(B, len - at); var b = o[i]; if (b.Length == want) { Marshal.Copy(b, 0, (IntPtr)(p + at), want); return; }
                    if (!CreateDecompressor(Alg, IntPtr.Zero, out var h)) { bad = true; return; } try { fixed (byte* q = b) if (!Decompress(h, q, (UIntPtr)(uint)b.Length, p + at, (UIntPtr)(uint)want, out var got) || (int)got != want) bad = true; } finally { CloseDecompressor(h); }
                }); if (bad) throw new InvalidDataException();
            }
        }
        static void Full(Stream s, byte[] b, int n) { int at = 0; while (at < n) { int k = s.Read(b, at, n - at); if (k <= 0) throw new EndOfStreamException(); at += k; } }
    }
}

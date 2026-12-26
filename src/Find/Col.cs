// 찾기 색인의 바탕: 주소가 바뀌지 않는 큰 배열(VirtualAlloc 예약 → 쓰는 만큼만 메모리) · 비트 묶음 · 나눠 하기
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace MapNow.Find
{
#if !LINUX
    static class Vm
    {
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr VirtualAlloc(IntPtr a, UIntPtr size, uint type, uint prot);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool VirtualFree(IntPtr a, UIntPtr size, uint type);
    }

#endif
    /// <summary>늘어나도 옮겨지지 않는 배열. 읽는 스레드가 있는 동안에도 뒤에 덧붙일 수 있고, 두 배로 늘리며 버리는 메모리가 없다</summary>
    public unsafe sealed class Col<T> : IDisposable where T : unmanaged
    {
        public T* P; public long Cap { get; private set; } readonly long _max;
        public Col(long max) { _max = max; P = (T*)Vm.VirtualAlloc(IntPtr.Zero, (UIntPtr)(ulong)(max * sizeof(T)), 0x2000, 1); if (P == null) throw new OutOfMemoryException(); }
        /// <summary>n 개까지 쓸 수 있게 (새 부분은 0)</summary>
        public void Ensure(long n)
        {
            if (n <= Cap) return; if (n > _max) throw new OutOfMemoryException("index is full");
            long step = Math.Max(1 << 16, 1 << 20) / sizeof(T), cap = Math.Min(_max, (n + step - 1) / step * step);
            if (Vm.VirtualAlloc((IntPtr)P, (UIntPtr)(ulong)(cap * sizeof(T)), 0x1000, 4) == IntPtr.Zero) throw new OutOfMemoryException(); Cap = cap;
        }
        public long Bytes => Cap * sizeof(T);
        public void Dispose() { if (P == null) return; Vm.VirtualFree((IntPtr)P, UIntPtr.Zero, 0x8000); P = null; Cap = 0; GC.SuppressFinalize(this); }
        ~Col() { if (P != null) Vm.VirtualFree((IntPtr)P, UIntPtr.Zero, 0x8000); }
    }

    public static class Par
    {
        public static int Threads = Math.Max(1, Math.Min(6, Environment.ProcessorCount - 1));
        /// <summary>0..n 을 조각으로 나눠 여러 스레드에서 (조각은 64 의 배수에서 시작 → 비트 묶음을 함께 써도 안전)</summary>
        public static void For(long n, long min, Action<long, long> body)
        {
            int k = (int)Math.Min(Threads * 2, Math.Max(1, n / Math.Max(1, min))); if (k <= 1) { if (n > 0) body(0, n); return; }
            long step = (n / k + 63) & ~63L; int parts = (int)((n + step - 1) / step);
            Parallel.For(0, parts, new ParallelOptions { MaxDegreeOfParallelism = Threads }, i => body(i * step, Math.Min(n, (i + 1) * step)));
        }
    }

    public static class Bits
    {
        public static ulong[] New(long n) => new ulong[(n + 63) >> 6];
        public static bool Get(ulong[] b, long i) => (b[i >> 6] >> (int)(i & 63) & 1) != 0;
        public static void Set(ulong[] b, long i) => b[i >> 6] |= 1UL << (int)(i & 63);
        public static int Count(ulong x) { x -= x >> 1 & 0x5555555555555555; x = (x & 0x3333333333333333) + (x >> 2 & 0x3333333333333333); return (int)((x + (x >> 4) & 0x0F0F0F0F0F0F0F0F) * 0x0101010101010101 >> 56); }
        public static long Count(ulong[] b) { long n = 0; foreach (var x in b) n += Count(x); return n; }
        static readonly int[] De = MakeDe(); static int[] MakeDe() { var r = new int[64]; for (int i = 0; i < 64; i++) r[(1UL << i) * 0x03f79d71b4cb0a89 >> 58] = i; return r; }
        public static int Low(ulong x) => De[(x & (ulong)-(long)x) * 0x03f79d71b4cb0a89 >> 58];
    }
}

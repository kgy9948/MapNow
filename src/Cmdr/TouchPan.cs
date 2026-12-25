// 손가락으로 끌어 굴리기 (WM_GESTURE 의 끌기만)
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MapNow
{
    public sealed class TouchPan
    {
        [StructLayout(LayoutKind.Sequential)] struct GI { public int cb; public uint flags, id; public IntPtr hwnd; public short x, y; public uint inst, seq; public ulong args; public uint extra; } [DllImport("user32.dll")] static extern bool GetGestureInfo(IntPtr h, ref GI g); [DllImport("user32.dll")] static extern bool CloseGestureInfoHandle(IntPtr h); int _y;
        /// <summary>끌기면 처리하고 true. move = 움직인 점 수, start = 끌기 시작 (누르기로 시작한 것을 그만둠)</summary>
        public bool Take(ref Message m, Action<int> move, Action start)
        {
            if (m.Msg != 0x119) return false; var g = new GI { cb = Marshal.SizeOf(typeof(GI)) }; if (!GetGestureInfo(m.LParam, ref g) || g.id != 4 /*PAN*/) return false;
            if ((g.flags & 1) != 0) { _y = g.y; start(); } else { int d = g.y - _y; _y = g.y; if (d != 0) move(d); } CloseGestureInfoHandle(m.LParam); m.Result = IntPtr.Zero; return true;
        }
    }
}

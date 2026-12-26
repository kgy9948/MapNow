// 어디서나 찾기 막대를 부르는 단축키. X11 에서는 직접 잡고, Wayland 에서는 데스크톱 포털(GlobalShortcuts)에 부탁함 (KDE · GNOME 48 이상 · Hyprland). 둘 다 안 되면 데스크톱의 단축키 설정에 넣을 명령을 알려 줌
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using NowKit;
using Tmds.DBus.Protocol;
#pragma warning disable CS0618

namespace MapNow
{
    static class Hotkey
    {
        public static string Key { get => Kit.Get("bar.key", "Ctrl+Alt+F"); set => Kit.Set("bar.key", value); } public static bool On { get => Kit.GetBool("bar.on", false); set => Kit.Set("bar.on", value); } public static event Action Changed;
        /// <summary>지금 어떻게 되어 있는지 (설정에 보임)</summary>
        public static string State { get; private set; } = ""; public static bool Works { get; private set; } public static string Command => (Kit.LaunchPath.Contains(' ') ? "'" + Kit.LaunchPath + "'" : Kit.LaunchPath) + " --bar";
        public static bool Wayland => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) || Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") == "wayland";
        static Action _stop; static int _gen;
        static void Set(bool ok, string s) { Works = ok; State = s; Kit.Log("단축키: " + s); Dispatcher.UIThread.Post(() => Changed?.Invoke()); }
        public static void Apply() { _stop?.Invoke(); _stop = null; int g = ++_gen; if (!On) { Works = false; State = ""; Changed?.Invoke(); return; } if (Wayland) Task.Run(() => Portal(g)); else X11(g); }
        static void Hit() => Dispatcher.UIThread.Post(Find.QuickBar.Toggle);

        // ── X11 ──
        [DllImport("libX11.so.6")] static extern IntPtr XOpenDisplay(string n); [DllImport("libX11.so.6")] static extern nuint XDefaultRootWindow(IntPtr d); [DllImport("libX11.so.6")] static extern nuint XStringToKeysym(string s); [DllImport("libX11.so.6")] static extern byte XKeysymToKeycode(IntPtr d, nuint k); [DllImport("libX11.so.6")] static extern int XGrabKey(IntPtr d, int code, uint mod, nuint w, int owner, int pm, int km); [DllImport("libX11.so.6")] static extern int XUngrabKey(IntPtr d, int code, uint mod, nuint w); [DllImport("libX11.so.6")] static extern int XSync(IntPtr d, int discard); [DllImport("libX11.so.6")] static extern int XPending(IntPtr d); [DllImport("libX11.so.6")] static extern unsafe int XNextEvent(IntPtr d, long* e); [DllImport("libX11.so.6")] static extern int XConnectionNumber(IntPtr d); [DllImport("libX11.so.6")] static extern int XCloseDisplay(IntPtr d); delegate int ErrH(IntPtr d, IntPtr e); [DllImport("libX11.so.6")] static extern IntPtr XSetErrorHandler(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] struct Pfd { public int fd; public short ev, re; } [DllImport("libc")] static extern unsafe int poll(Pfd* f, nuint n, int ms);
        static bool _bad; static readonly ErrH OnErr = (d, e) => { if (d == _mine) { _bad = true; return 0; } return _old != IntPtr.Zero ? Marshal.GetDelegateForFunctionPointer<ErrH>(_old)(d, e) : 0; }; static IntPtr _mine, _old;
        /// <summary>"Ctrl+Alt+F" → 누름쇠(X11 의 비트)와 키 이름</summary>
        public static bool Parse(string s, out uint mod, out string key) { mod = 0; key = null; foreach (var p in s.Split('+').Select(x => x.Trim())) switch (p.ToLowerInvariant()) { case "": break; case "ctrl": case "control": mod |= 4; break; case "alt": mod |= 8; break; case "shift": mod |= 1; break; case "super": case "win": case "meta": mod |= 64; break; default: key = p.Length == 1 ? p.ToLowerInvariant() : p.ToLowerInvariant() == "space" ? "space" : char.ToUpperInvariant(p[0]) + p.Substring(1); break; } return key != null && (mod != 0 || key.Length > 1 && key[0] == 'F'); }
        static unsafe void X11(int g)
        {
            if (!Parse(Key, out uint mod, out var name)) { Set(false, "쓸 수 없는 단축키입니다"); return; } bool stop = false; _stop = () => stop = true; new Thread(() =>
            {
                try
                {
                    var d = XOpenDisplay(null); if (d == IntPtr.Zero) { Set(false, "화면에 연결하지 못해 단축키를 쓸 수 없습니다"); return; } _mine = d; if (_old == IntPtr.Zero) _old = XSetErrorHandler(Marshal.GetFunctionPointerForDelegate(OnErr)); var root = XDefaultRootWindow(d); int code = XKeysymToKeycode(d, XStringToKeysym(name)); if (code == 0) { Set(false, "이 자판에 없는 키입니다"); XCloseDisplay(d); return; }
                    _bad = false; foreach (uint x in new uint[] { 0, 2, 16, 18 }) XGrabKey(d, code, mod | x, root, 0, 1, 1); XSync(d, 0); if (_bad) { Set(false, "다른 프로그램이 이미 쓰는 단축키입니다. 다른 것을 골라 주세요."); XCloseDisplay(d); return; } if (g == _gen) Set(true, "켜짐"); long* e = stackalloc long[24]; var f = new Pfd { fd = XConnectionNumber(d), ev = 1 }; while (!stop) { while (XPending(d) > 0) { XNextEvent(d, e); if ((int)e[0] == 2) Hit(); } if (poll(&f, 1, 1000) < 0) Thread.Sleep(100); } foreach (uint x in new uint[] { 0, 2, 16, 18 }) XUngrabKey(d, code, mod | x, root); XCloseDisplay(d);
                }
                catch (Exception ex) { Kit.Log("단축키: " + ex.Message); Set(false, "단축키를 쓸 수 없습니다"); }
            }) { IsBackground = true, Name = "hotkey" }.Start();
        }

        // ── Wayland: org.freedesktop.portal.GlobalShortcuts ──
        const string P = "org.freedesktop.portal.Desktop", O = "/org/freedesktop/portal/desktop", I = "org.freedesktop.portal.GlobalShortcuts";
        const string No = "이 데스크톱은 앱이 단축키를 정하게 해 주지 않습니다. 데스크톱의 키보드 단축키 설정에 아래 명령을 넣어 주세요.";
        static string Trigger() { Parse(Key, out uint m, out var k); return ((m & 4) != 0 ? "CTRL+" : "") + ((m & 8) != 0 ? "ALT+" : "") + ((m & 1) != 0 ? "SHIFT+" : "") + ((m & 64) != 0 ? "LOGO+" : "") + k; }
        static async Task Portal(int g)
        {
            DBusConnection c = null; try
            {
                if (DBusAddress.Session is not { } addr) { Set(false, No); return; } c = new DBusConnection(addr); await c.ConnectAsync(); uint ver; try { ver = await c.CallMethodAsync(Prop(c), (Message m, object s) => { var r = m.GetBodyReader(); return r.ReadVariantValue().GetUInt32(); }); } catch (DBusErrorReplyException) { Set(false, No); c.Dispose(); return; }
                string id = Kit.Meta.Cmd + Environment.ProcessId, session = null; var made = await Request(c, id + "a", (ref MessageWriter w) => { w.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = id + "a", ["session_handle_token"] = id }); }, "CreateSession", "a{sv}"); if (made.code != 0 || !made.res.TryGetValue("session_handle", out var sh)) { Set(false, No); c.Dispose(); return; } session = sh.Type == VariantValueType.ObjectPath ? sh.GetObjectPathAsString() : sh.GetString();
                await c.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = I, Member = "Activated", Path = O }, (Message m, object s) => { var r = m.GetBodyReader(); return r.ReadObjectPathAsString() == session ? r.ReadString() : null; }, (Exception ex, string s, object a, object b) => { if (ex == null && s == "bar") Hit(); }, ObserverFlags.None);
                var got = await Request(c, id + "b", (ref MessageWriter w) => { w.WriteObjectPath(session); var arr = w.WriteArrayStart(DBusType.Struct); w.WriteStructureStart(); w.WriteString("bar"); w.WriteDictionary(new Dictionary<string, VariantValue> { ["description"] = I18n.T("찾기 막대 열기"), ["preferred_trigger"] = Trigger() }); w.WriteArrayEnd(arr); w.WriteString(""); w.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = id + "b" }); }, "BindShortcuts", "oa(sa{sv})sa{sv}");
                if (g != _gen) { c.Dispose(); return; } if (got.code != 0) { Set(false, got.code == 1 ? "데스크톱이 묻는 창에서 거절해 단축키를 쓰지 않습니다" : No); c.Dispose(); return; } var keep = c; _stop = () => keep.Dispose(); Set(true, "켜짐 — 실제 키는 데스크톱의 단축키 설정에서 정한 것을 따릅니다");
            }
            catch (Exception ex) { Kit.Log("포털: " + ex.Message); c?.Dispose(); if (g == _gen) Set(false, No); }
        }
        static MessageBuffer Prop(DBusConnection c) { using var w = c.GetMessageWriter(); w.WriteMethodCallHeader(P, O, "org.freedesktop.DBus.Properties", "Get", "ss"); w.WriteString(I); w.WriteString("version"); return w.CreateMessage(); }
        delegate void Body(ref MessageWriter w); static MessageBuffer Msg(DBusConnection c, string member, string sig, Body b) { var w = c.GetMessageWriter(); try { w.WriteMethodCallHeader(P, O, I, member, sig); b(ref w); return w.CreateMessage(); } finally { w.Dispose(); } }
        /// <summary>포털에 부탁하고 답(Request 의 Response 신호)을 기다림: 사용자가 창에서 고르는 동안까지</summary>
        static async Task<(uint code, Dictionary<string, VariantValue> res)> Request(DBusConnection c, string token, Body a, string member, string sig)
        {
            var tcs = new TaskCompletionSource<(uint, Dictionary<string, VariantValue>)>(TaskCreationOptions.RunContinuationsAsynchronously); string path = "/org/freedesktop/portal/desktop/request/" + c.UniqueName.TrimStart(':').Replace('.', '_') + "/" + token; using var sub = await c.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = "org.freedesktop.portal.Request", Member = "Response", Path = path }, (Message m, object s) => { var r = m.GetBodyReader(); return (r.ReadUInt32(), r.ReadDictionaryOfStringToVariantValue()); }, (Exception ex, (uint, Dictionary<string, VariantValue>) v, object x, object y) => { if (ex != null) tcs.TrySetException(ex); else tcs.TrySetResult(v); }, ObserverFlags.None);
            await c.CallMethodAsync(Msg(c, member, sig, a), (Message m, object s) => m.GetBodyReader().ReadObjectPathAsString()); return await tcs.Task.WaitAsync(TimeSpan.FromMinutes(3));
        }
    }
}

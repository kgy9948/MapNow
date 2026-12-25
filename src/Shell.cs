// 탐색기 연결 (모두 현재 사용자 범위 → 관리자 권한 필요 없음)
//  · 오른쪽 클릭 › MapNow › 복사… · 이동… · 여기에 붙여넣기
//  · 폴더 빈 곳 오른쪽 클릭 › MapNow 로 붙여넣기
//  · 보내기 › MapNow
//  · 오른쪽 끌기 메뉴 · 끌어서 놓기 대체 (MapNowShell.dll, x64 탐색기 확장 — 버전별 사본을 등록해 업데이트 때 잠기지 않게)
// 그리고 여러 파일을 골라 메뉴를 누르면 탐색기가 파일마다 프로세스를 띄우므로 첫 프로세스가 나머지를 모아 한 번에,
// 이미 켜져 있는 MapNow 가 있으면 그쪽 대기열로 넘긴다.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using NowKit;

namespace MapNow
{
    public static class Shell
    {
        const string Cls = @"Software\Classes\";
        public const string Clsid = "{6A1E5C1B-3F4D-4B8E-9C2A-4D61A7B3E0F5}";
        const string CfgKey = @"Software\NAMU.LABS\MapNow";   // 레지스트리 이름표(메뉴 · 끌기 DLL · 설정)는 옛 이름 그대로: 이미 등록된 것을 이어받고 두 번 나오지 않게
        static string Exe => Kit.ExePath;

        public static bool MenuOn { get { using (var k = Registry.CurrentUser.OpenSubKey(Cls + @"*\shell\MapNow")) return k != null; } }
        public static bool SendToOn => File.Exists(SendToPath);
        public static bool DllOn { get { using (var k = Registry.CurrentUser.OpenSubKey(Cls + @"Directory\shellex\DragDropHandlers\MapNow")) return k != null; } }
        public static bool DragDefaultOn { get { using (var k = Registry.CurrentUser.OpenSubKey(CfgKey)) return DllOn && k?.GetValue("DragDefault") is int v && v == 1; } }
        static string SendToPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "SwiftHaul.lnk");
        static string OldSendTo => Path.Combine(Path.GetDirectoryName(SendToPath), "MapNow.lnk");
        public static string DllSource => Path.Combine(Kit.ExeDir, "MapNowShell.dll");
        public static bool DllAvailable => File.Exists(DllSource) && Environment.Is64BitOperatingSystem;

        static void Verb(string key, string text, string args, int flags = 0)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Cls + key))
            {
                k.SetValue("MUIVerb", text);
                k.SetValue("Icon", "\"" + Exe + "\",0");
                k.SetValue("MultiSelectModel", "Player");
                if (flags != 0) k.SetValue("CommandFlags", flags, RegistryValueKind.DWord);
                using (var c = k.CreateSubKey("command")) c.SetValue("", "\"" + Exe + "\" " + args);
            }
        }
        static void Del(string key) { try { Registry.CurrentUser.DeleteSubKeyTree(Cls + key, false); } catch { } }

        public static void SetMenu(bool on)
        {
            foreach (var root in new[] { "*", "Directory", "Drive" }) Del(root + @"\shell\MapNow");
            Del(@"Directory\Background\shell\MapNow.Paste");
            if (on)
            {
                foreach (var root in new[] { "*", "Directory", "Drive" })
                {
                    string r = root + @"\shell\MapNow";
                    using (var k = Registry.CurrentUser.CreateSubKey(Cls + r))
                    {
                        k.SetValue("MUIVerb", "SwiftHaul");
                        k.SetValue("Icon", "\"" + Exe + "\",0");
                        k.SetValue("SubCommands", "");
                    }
                    if (root != "Drive")
                    {
                        Verb(r + @"\shell\01copy", I18n.T("복사할 곳 고르기…"), "--copy-to \"%1\"");
                        Verb(r + @"\shell\02move", I18n.T("이동할 곳 고르기…"), "--move-to \"%1\"");
                    }
                    if (root != "*") Verb(r + @"\shell\03paste", I18n.T("이 폴더에 붙여넣기"), "--paste \"%1\"", root == "Drive" ? 0 : 0x20);
                }
                Verb(@"Directory\Background\shell\MapNow.Paste", I18n.T("SwiftHaul 로 붙여넣기"), "--paste \"%V\"");
            }
            Notify();
        }

        public static void SetSendTo(bool on)
        {
            try { foreach (var f in Directory.GetFiles(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "*.lnk")) if (string.Equals(ShellLink.Target(f), Exe, StringComparison.OrdinalIgnoreCase)) File.Delete(f); } catch { }
            if (on) ShellLink.Create(SendToPath, Exe, "--sendto", "SwiftHaul", Exe);
        }

        // ── 탐색기 확장 DLL (오른쪽 끌기 메뉴 · 끌어서 놓기 대체) ──
        static string DllDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NAMU.LABS", "MapNow", "shell");

        /// <summary>DLL 을 버전별 사본으로 두고 등록. 탐색기는 사본을 잡고 있으므로 설치 폴더의 원본은 업데이트 때 바꿀 수 있다</summary>
        public static void SetDll(bool on)
        {
            Unregister();
            if (!on || !DllAvailable) { WriteCfg(); Notify(); return; }
            Directory.CreateDirectory(DllDir);
            string ver = new FileInfo(DllSource).LastWriteTimeUtc.Ticks.ToString("x") + "-" + new FileInfo(DllSource).Length.ToString("x");
            string copy = Path.Combine(DllDir, "MapNowShell-" + Kit.Version + "-" + ver + ".dll");
            if (!File.Exists(copy)) File.Copy(DllSource, copy, true);
            // 예전 사본 정리 (탐색기가 잡고 있으면 다음에)
            foreach (var f in Directory.GetFiles(DllDir, "MapNowShell-*.dll")) if (!string.Equals(f, copy, StringComparison.OrdinalIgnoreCase)) try { File.Delete(f); } catch { }
            using (var k = Registry.CurrentUser.CreateSubKey(Cls + @"CLSID\" + Clsid))
            {
                k.SetValue("", "SwiftHaul drag & drop");
                using (var s = k.CreateSubKey("InprocServer32")) { s.SetValue("", copy); s.SetValue("ThreadingModel", "Apartment"); }
            }
            foreach (var root in new[] { "Directory", "Drive", "Folder" })
                using (var k = Registry.CurrentUser.CreateSubKey(Cls + root + @"\shellex\DragDropHandlers\MapNow")) k.SetValue("", Clsid);
            try { using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Approved")) k.SetValue(Clsid, "SwiftHaul drag & drop"); } catch { }
            WriteCfg();
            Notify();
        }

        static void Unregister()
        {
            foreach (var root in new[] { "Directory", "Drive", "Folder" }) Del(root + @"\shellex\DragDropHandlers\MapNow");
            Del(@"CLSID\" + Clsid);
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Approved", true)) k?.DeleteValue(Clsid, false); } catch { }
        }

        /// <summary>DLL 이 읽는 설정: 실행 파일 위치 · 끌어서 놓기 대체 켬 · 메뉴 글자 (언어)</summary>
        public static void WriteCfg()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(CfgKey))
            {
                k.SetValue("Exe", Exe);
                k.SetValue("DragDefault", PrefDragDefault && PrefDll ? 1 : 0, RegistryValueKind.DWord);
                k.SetValue("TextCopy", I18n.T("SwiftHaul 로 여기에 복사"));
                k.SetValue("TextMove", I18n.T("SwiftHaul 로 여기에 이동"));
            }
        }

        public static bool PrefMenu { get => Kit.GetBool("shell.menu", !Kit.Portable); set { Kit.Set("shell.menu", value); SetMenu(value); } }
        public static bool PrefSendTo { get => Kit.GetBool("shell.sendto", !Kit.Portable); set { Kit.Set("shell.sendto", value); SetSendTo(value); } }
        /// <summary>오른쪽 끌기 메뉴 (DLL 등록)</summary>
        public static bool PrefDll { get => Kit.GetBool("shell.rdrag", !Kit.Portable); set { Kit.Set("shell.rdrag", value); SetDll(value || PrefDragDefault); } }
        /// <summary>끌어서 놓기를 MapNow 가 맡기 (기본 꺼짐)</summary>
        public static bool PrefDragDefault { get => Kit.GetBool("shell.dragdefault", false); set { Kit.Set("shell.dragdefault", value); if (value && !PrefDll) Kit.Set("shell.rdrag", true); SetDll(PrefDll || value); } }

        /// <summary>창을 열 때: 바라는 상태대로 등록 (제거 → 다시 설치한 경우 포함)</summary>
        public static void Sync()
        {
            if (App.Test.Length > 0) return;   // 시험 중에는 사용자의 탐색기 등록을 건드리지 않음
            try
            {
                I18n.Init(Kit.Get("lang", "auto"));
                if (PrefMenu && !MenuOn) SetMenu(true);
                if (PrefSendTo && !SendToOn) SetSendTo(true);
                if ((PrefDll || PrefDragDefault) && !DllOn && DllAvailable) SetDll(true);
            }
            catch (Exception ex) { Kit.Log("탐색기 연결 실패: " + ex.Message); }
        }

        /// <summary>설치 위치 · 버전이 바뀌었으면 켜 둔 연결을 새로 씀</summary>
        public static void Refresh()
        {
            if (App.Test.Length > 0) return;
            try
            {
                using (var m = Registry.CurrentUser.OpenSubKey(Cls + @"*\shell\MapNow")) using (var k = m?.OpenSubKey(@"shell\01copy\command"))
                    if (k != null && (!((k.GetValue("") as string) ?? "").Contains(Exe) || m.GetValue("MUIVerb") as string != "SwiftHaul")) SetMenu(true);   // 옛 이름이 적힌 메뉴도 새로 씀
                if (File.Exists(OldSendTo)) { var t = ShellLink.Target(OldSendTo); if (string.IsNullOrEmpty(t) || !File.Exists(t) || string.Equals(t, Exe, StringComparison.OrdinalIgnoreCase)) { File.Delete(OldSendTo); SetSendTo(true); } }
                using (var k = Registry.CurrentUser.OpenSubKey(Cls + @"CLSID\" + Clsid + @"\InprocServer32"))
                    if (k != null && !((k.GetValue("") as string) ?? "").Contains("MapNowShell-" + Kit.Version + "-")) SetDll(true);
                using (var k = Registry.CurrentUser.OpenSubKey(CfgKey))
                    if (k != null && !string.Equals(k.GetValue("Exe") as string, Exe, StringComparison.OrdinalIgnoreCase)) WriteCfg();
            }
            catch { }
        }

        /// <summary>제거할 때 (설치 프로그램이 --unregister 로 부름)</summary>
        public static void RemoveAll()
        {
            SetMenu(false); SetSendTo(false); Unregister();
            try { Registry.CurrentUser.DeleteSubKeyTree(CfgKey, false); } catch { }
            Notify();
            // 탐색기가 잡고 있는 DLL 사본은 다시 시작할 때 지움
            try
            {
                if (Directory.Exists(DllDir))
                    foreach (var f in Directory.GetFiles(DllDir)) try { File.Delete(f); } catch { Native.MoveFileExW(f, null, Native.MOVEFILE_DELAY_UNTIL_REBOOT); }
            }
            catch { }
        }

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int e, int f, IntPtr a, IntPtr b);
        static void Notify() { try { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); } catch { } }

        // ── 여러 프로세스의 경로 모으기 ──
        /// <summary>같은 명령으로 거의 동시에 뜬 다른 MapNow 들의 경로를 모은다. null = 이 프로세스는 넘겨주고 끝낼 것</summary>
        public static List<string> Collect(string verb, IEnumerable<string> mine)
        {
            string id = verb.Trim('-') + "." + System.Diagnostics.Process.GetCurrentProcess().SessionId + App.Test;
            using (var mx = new Mutex(false, @"Local\NAMU.LABS.MapNow.collect." + id))
            {
                bool owner = false;
                try { owner = mx.WaitOne(0); } catch (AbandonedMutexException) { owner = true; }
                if (!owner)
                {
                    try
                    {
                        using (var c = new NamedPipeClientStream(".", "MapNow.collect." + id, PipeDirection.Out))
                        {
                            c.Connect(2500);
                            var b = Encoding.UTF8.GetBytes(string.Join("\n", mine));
                            c.Write(b, 0, b.Length); c.Flush();
                            return null;
                        }
                    }
                    catch { return mine.ToList(); }
                }
                var all = new List<string>(mine);
                try
                {
                    int idle = 0;
                    while (idle < 2)
                    {
                        using (var s = new NamedPipeServerStream("MapNow.collect." + id, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
                        {
                            var ar = s.BeginWaitForConnection(null, null);
                            if (!ar.AsyncWaitHandle.WaitOne(idle == 0 ? 500 : 250)) { idle++; try { s.Dispose(); } catch { } continue; }
                            s.EndWaitForConnection(ar);
                            idle = 0;
                            using (var r = new StreamReader(s, Encoding.UTF8)) foreach (var l in r.ReadToEnd().Split('\n')) if (l.Trim().Length > 0) all.Add(l.Trim());
                        }
                    }
                }
                catch (Exception ex) { Kit.Log("경로 모으기 실패: " + ex.Message); }
                finally { try { mx.ReleaseMutex(); } catch { } }
                return all.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }
        }

        // ── 이미 켜진 MapNow 에 작업 넘기기 ──
        static string JobPipe => "MapNow.jobs." + System.Diagnostics.Process.GetCurrentProcess().SessionId + App.Test;

        /// <summary>켜진 MapNow 가 있으면 작업 요청을 보내고 true</summary>
        public static bool SendToRunning(Dictionary<string, object> req)
        {
            try
            {
                using (var c = new NamedPipeClientStream(".", JobPipe, PipeDirection.InOut, PipeOptions.None, System.Security.Principal.TokenImpersonationLevel.Identification))
                {
                    c.Connect(400);
                    if (!req.ContainsKey("id")) req["id"] = Guid.NewGuid().ToString("N");   // 다시 보내도 한 번만 처리
                    var b = Encoding.UTF8.GetBytes(MiniJson.Write(req) + "\n");
                    c.Write(b, 0, b.Length); c.Flush();
                    var buf = new byte[16];
                    var t = c.ReadAsync(buf, 0, buf.Length);
                    if (!t.Wait(5000)) return true;   // 받았지만 대답이 늦음 → 다시 보내지 않음
                    return t.Result > 0 && buf[0] == (byte)'o';
                }
            }
            catch { return false; }
        }

        /// <summary>작업 요청 받기 (주 MapNow 창이 켜져 있는 동안)</summary>
        static readonly HashSet<string> _seen = new HashSet<string>();
        public static void Listen(Action<Dictionary<string, object>> got)
        {
            var th = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        using (var s = new NamedPipeServerStream(JobPipe, PipeDirection.InOut, 4, PipeTransmissionMode.Byte))
                        {
                            s.WaitForConnection();
                            var sb = new StringBuilder(); var buf = new byte[65536];
                            while (true) { int n = s.Read(buf, 0, buf.Length); if (n <= 0) break; sb.Append(Encoding.UTF8.GetString(buf, 0, n)); if (sb.ToString().EndsWith("\n")) break; }
                            // 관리자 권한으로 켜져 있으면 관리자 권한인 프로그램의 부탁만 (보통 권한 프로그램이 복사 · 이동을 시켜 관리자 파일을 바꾸지 못하게)
                            if (Kit.IsAdmin) { bool up = false; try { s.RunAsClient(() => { using (var id = System.Security.Principal.WindowsIdentity.GetCurrent(System.Security.Principal.TokenAccessLevels.Query)) up = Find.Admins.Elevated(id.Token); }); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is System.Security.SecurityException) { } if (!up) { s.Write(new[] { (byte)'x' }, 0, 1); continue; } }
                            var req = MiniJson.Obj(MiniJson.Parse(sb.ToString().Trim()));
                            string id = MiniJson.Str(req, "id");
                            if (req != null && (id == null || _seen.Add(id))) got(req);
                            s.Write(new[] { (byte)'o', (byte)'k' }, 0, 2); s.Flush();
                            try { s.WaitForPipeDrain(); } catch { }
                        }
                    }
                    catch (Exception ex) { Kit.Log("작업 받기 실패: " + ex.Message); Thread.Sleep(300); }
                }
            }) { IsBackground = true, Name = "jobpipe" };
            th.Start();
        }
    }
}

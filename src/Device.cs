// 휴대폰 · 카메라 같은 '드라이브 문자가 없는' 기기 (MTP · WPD): 탐색기와 같은 Windows 셸 복사 엔진(IFileOperation)으로 주고받는다.
// 경로 표기:  mtp:기기 이름\저장소\폴더   (예: mtp:Galaxy S24\내부 저장공간\DCIM)  또는 셸 구문 이름 "::{20D04FE0-…}\…"
// USB 메모리 · SD 카드는 드라이브 문자가 있어 MapNow 엔진이 그대로 처리한다 (여기는 드라이브 문자가 없는 기기만).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NowKit;

namespace MapNow
{
    public static class Device
    {
        // ── COM ──
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetParent(out IShellItem p);
            [PreserveSig] int GetDisplayName(uint sigdn, out IntPtr name);
            [PreserveSig] int GetAttributes(uint mask, out uint attrs);
            [PreserveSig] int Compare(IShellItem o, uint hint, out int order);
        }
        [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumShellItems
        {
            [PreserveSig] int Next(uint n, out IShellItem item, out uint got);
            [PreserveSig] int Skip(uint n); [PreserveSig] int Reset(); [PreserveSig] int Clone(out IEnumShellItems e);
        }
        [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItemArray
        {
            [PreserveSig] int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetPropertyStore(int flags, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetPropertyDescriptionList(IntPtr key, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetAttributes(int flags, uint mask, out uint attrs);
            [PreserveSig] int GetCount(out uint n);
            [PreserveSig] int GetItemAt(uint i, out IShellItem item);
            [PreserveSig] int EnumItems(out IntPtr e);
        }
        [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            [PreserveSig] int Advise(IFileOperationProgressSink sink, out uint cookie);
            [PreserveSig] int Unadvise(uint cookie);
            [PreserveSig] int SetOperationFlags(uint flags);
            [PreserveSig] int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string msg);
            [PreserveSig] int SetProgressDialog(IntPtr dlg);
            [PreserveSig] int SetProperties(IntPtr props);
            [PreserveSig] int SetOwnerWindow(IntPtr hwnd);
            [PreserveSig] int ApplyPropertiesToItem(IShellItem item);
            [PreserveSig] int ApplyPropertiesToItems(IntPtr items);
            [PreserveSig] int RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
            [PreserveSig] int RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string name);
            [PreserveSig] int MoveItem(IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName, IntPtr sink);
            [PreserveSig] int MoveItems(IntPtr items, IShellItem dest);
            [PreserveSig] int CopyItem(IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName, IntPtr sink);
            [PreserveSig] int CopyItems(IntPtr items, IShellItem dest);
            [PreserveSig] int DeleteItem(IShellItem item, IntPtr sink);
            [PreserveSig] int DeleteItems(IntPtr items);
            [PreserveSig] int NewItem(IShellItem dest, uint attrs, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IntPtr sink);
            [PreserveSig] int PerformOperations();
            [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }
        [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IFileOperationProgressSink
        {
            [PreserveSig] int StartOperations();
            [PreserveSig] int FinishOperations(int hr);
            [PreserveSig] int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, int hr, IShellItem created);
            [PreserveSig] int PreMoveItem(uint flags, IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostMoveItem(uint flags, IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName, int hr, IShellItem created);
            [PreserveSig] int PreCopyItem(uint flags, IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostCopyItem(uint flags, IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName, int hr, IShellItem created);
            [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
            [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int hr, IShellItem created);
            [PreserveSig] int PreNewItem(uint flags, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostNewItem(uint flags, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName, [MarshalAs(UnmanagedType.LPWStr)] string template, uint attrs, int hr, IShellItem created);
            [PreserveSig] int UpdateProgress(uint total, uint done);
            [PreserveSig] int ResetTimer(); [PreserveSig] int PauseTimer(); [PreserveSig] int ResumeTimer();
        }
        [ComImport, Guid("3ad05575-8857-4850-9277-11b85bdb8e09")] class FileOperationRCW { }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr bc, ref Guid riid, out IShellItem item);
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderItem(ref Guid fid, int flags, IntPtr token, ref Guid riid, out IShellItem item);
        [DllImport("shell32.dll")] static extern int SHCreateShellItemArrayFromShellItem(IShellItem item, ref Guid riid, out IShellItemArray arr);
        [DllImport("shell32.dll")] static extern int SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)] object o, out IntPtr pidl);
        [DllImport("shell32.dll")] static extern int SHCreateShellItemArrayFromIDLists(uint n, IntPtr[] pidls, out IShellItemArray arr);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);

        const uint SIGDN_NORMALDISPLAY = 0, SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000, SIGDN_FILESYSPATH = 0x80058000;
        const uint SFGAO_FOLDER = 0x20000000, SFGAO_FILESYSTEM = 0x40000000, SFGAO_STREAM = 0x00400000;
        static Guid IID_ShellItem = typeof(IShellItem).GUID, BHID_EnumItems = new Guid("94f60519-2850-4924-aa5a-d15e84868039"), IID_Enum = typeof(IEnumShellItems).GUID;
        static Guid FOLDERID_ComputerFolder = new Guid("0AC0837C-BBF8-452A-850D-79D08E667CA7");

        static string Name(IShellItem it, uint sigdn)
        {
            if (it == null || it.GetDisplayName(sigdn, out IntPtr p) != 0 || p == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUni(p); } finally { CoTaskMemFree(p); }
        }
        static uint Attrs(IShellItem it, uint mask) { it.GetAttributes(mask, out uint a); return a; }

        /// <summary>드라이브 문자 · UNC 가 아닌 위치 (mtp: 또는 셸 구문 이름)</summary>
        public static bool Is(string p) => p != null && (p.StartsWith("mtp:", StringComparison.OrdinalIgnoreCase) || p.StartsWith("adb:", StringComparison.OrdinalIgnoreCase) || p.StartsWith("::") || p.StartsWith("shell:", StringComparison.OrdinalIgnoreCase));

        static List<IShellItem> Children(IShellItem folder)
        {
            var res = new List<IShellItem>();
            if (folder.BindToHandler(IntPtr.Zero, ref BHID_EnumItems, ref IID_Enum, out IntPtr pe) != 0 || pe == IntPtr.Zero) return res;
            var e = (IEnumShellItems)Marshal.GetObjectForIUnknown(pe); Marshal.Release(pe);
            while (e.Next(1, out var it, out uint got) == 0 && got == 1) res.Add(it);
            return res;
        }

        [ComImport, Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem2
        {
            [PreserveSig] int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv); [PreserveSig] int GetParent(out IShellItem p); [PreserveSig] int GetDisplayName(uint sigdn, out IntPtr name); [PreserveSig] int GetAttributes(uint mask, out uint attrs); [PreserveSig] int Compare(IShellItem o, uint hint, out int order);
            [PreserveSig] int GetPropertyStore(int f, ref Guid r, out IntPtr p); [PreserveSig] int GetPropertyStoreWithCreateObject(int f, IntPtr u, ref Guid r, out IntPtr p); [PreserveSig] int GetPropertyStoreForKeys(IntPtr k, uint n, int f, ref Guid r, out IntPtr p); [PreserveSig] int GetPropertyDescriptionList(ref PKEY k, ref Guid r, out IntPtr p);
            [PreserveSig] int Update(IntPtr b); [PreserveSig] int GetProperty(ref PKEY k, IntPtr v); [PreserveSig] int GetCLSID(ref PKEY k, out Guid g); [PreserveSig] int GetFileTime(ref PKEY k, out long ft); [PreserveSig] int GetInt32(ref PKEY k, out int v); [PreserveSig] int GetString(ref PKEY k, out IntPtr s); [PreserveSig] int GetUInt32(ref PKEY k, out uint v); [PreserveSig] int GetUInt64(ref PKEY k, out ulong v); [PreserveSig] int GetBool(ref PKEY k, out int v);
        }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PKEY { public Guid F; public int Id; }
        /// <summary>기기 폴더 안 항목 (파일 관리자용)</summary>
        public static List<(string name, bool dir, long size, DateTime time)> Browse(string p)
        {
            var storage = new Guid("B725F130-47EF-101A-A5F1-02608C9EEBAC"); var r = new List<(string, bool, long, DateTime)>();
            foreach (var it in Children(Resolve(p)))
            {
                bool dir = (Attrs(it, SFGAO_FOLDER) & SFGAO_FOLDER) != 0; long size = 0; DateTime t = default(DateTime);
                if (it is IShellItem2 i2)
                {
                    var ks = new PKEY { F = storage, Id = 12 }; var kt = new PKEY { F = storage, Id = 14 };
                    if (!dir && i2.GetUInt64(ref ks, out ulong n) == 0) size = (long)n;
                    if (i2.GetFileTime(ref kt, out long ft) == 0 && ft > 0) try { t = DateTime.FromFileTime(ft); } catch { }
                }
                r.Add((Name(it, SIGDN_NORMALDISPLAY), dir, size, t));
            }
            return r;
        }
        /// <summary>기기 항목 지우기 · 이름 바꾸기 · 새 폴더 (셸 엔진, STA 에서)</summary>
        public static void DeleteItems(IEnumerable<string> ps) { Oper(op => { foreach (var p in ps) op.DeleteItem(Resolve(p), IntPtr.Zero); }); }
        public static void RenameItem(string p, string name) { Oper(op => op.RenameItem(Resolve(p), name, IntPtr.Zero)); }
        public static void MakeFolder(string parent, string name) { NewFolder(Resolve(parent), name); }
        static void Oper(Action<IFileOperation> f)
        {
            var op = (IFileOperation)new FileOperationRCW(); op.SetOperationFlags(0x0004 | 0x0400 | 0x0010);
            f(op); int hr = op.PerformOperations(); Marshal.ReleaseComObject(op); if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        }

        static IShellItem ThisPc() { SHGetKnownFolderItem(ref FOLDERID_ComputerFolder, 0, IntPtr.Zero, ref IID_ShellItem, out var pc); return pc; }

        /// <summary>내 PC 아래, 드라이브 문자가 없는 기기 (휴대폰 · 카메라 · MTP 플레이어)</summary>
        public static List<string> List()
        {
            var r = new List<string>(); if (App.Test.Length > 0) return r;
            try
            {
                foreach (var it in Children(ThisPc()))
                {
                    uint a = Attrs(it, SFGAO_FOLDER | SFGAO_FILESYSTEM);
                    string parse = Name(it, SIGDN_DESKTOPABSOLUTEPARSING) ?? "";
                    // 기기(WPD): 폴더이지만 파일 시스템이 아니고, 구문 이름에 \\?\ (장치 경로) 가 들어 있음
                    if ((a & SFGAO_FOLDER) != 0 && (a & SFGAO_FILESYSTEM) == 0 && parse.Contains(@"\\?\")) r.Add("mtp:" + Name(it, SIGDN_NORMALDISPLAY));
                }
            }
            catch (Exception ex) { Kit.Log("기기 목록 실패: " + ex.Message); }
            return r;
        }

        /// <summary>표기를 셸 항목으로 (없으면 예외)</summary>
        public static IShellItem Resolve(string p) => Resolve(p, false);
        /// <summary>create = 마지막 폴더들이 없으면 만듦 (대상 폴더)</summary>
        public static IShellItem Resolve(string p, bool create)
        {
            if (!p.StartsWith("mtp:", StringComparison.OrdinalIgnoreCase))
            {
                if (SHCreateItemFromParsingName(p, IntPtr.Zero, ref IID_ShellItem, out var si) != 0) throw new IOException(I18n.F("기기 위치를 찾을 수 없음: {0}", p));
                return si;
            }
            var parts = p.Substring(4).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var cur = ThisPc();
            string walked = "mtp:";
            foreach (var part in parts)
            {
                var next = Children(cur).FirstOrDefault(c => string.Equals(Name(c, SIGDN_NORMALDISPLAY), part, StringComparison.OrdinalIgnoreCase));
                if (next == null && create && walked.Count(ch => ch == '\\') >= 2) next = NewFolder(cur, part);   // 기기 \ 저장소 아래부터만 만듦
                if (next == null) throw new IOException(I18n.F("기기 위치를 찾을 수 없음: {0}", walked + part) + (walked == "mtp:" ? "\n" + I18n.T("휴대폰이 연결되어 있고 USB 연결 방식이 '파일 전송' 인지, 잠금이 풀려 있는지 확인하세요.") : ""));
                cur = next; walked += part + "\\";
            }
            return cur;
        }

        /// <summary>셸 항목을 다시 쓸 수 있는 표기로: 파일 시스템이면 경로, 기기면 mtp:이름\…</summary>
        public static string Describe(IShellItem it)
        {
            string fs = Name(it, SIGDN_FILESYSPATH);
            if (!string.IsNullOrEmpty(fs)) return fs;
            var names = new List<string>();
            var cur = it;
            var pc = Name(ThisPc(), SIGDN_DESKTOPABSOLUTEPARSING);
            for (int guard = 0; cur != null && guard < 64; guard++)
            {
                if (string.Equals(Name(cur, SIGDN_DESKTOPABSOLUTEPARSING), pc, StringComparison.OrdinalIgnoreCase)) return "mtp:" + string.Join("\\", names.AsEnumerable().Reverse());
                names.Add(Name(cur, SIGDN_NORMALDISPLAY));
                if (cur.GetParent(out var par) != 0) break;
                cur = par;
            }
            return Name(it, SIGDN_DESKTOPABSOLUTEPARSING);   // 내 PC 아래가 아니면 구문 이름 그대로
        }

        public static string Leaf(string p) { var s = p.TrimEnd('\\'); int i = s.LastIndexOf('\\'); return i >= 0 ? s.Substring(i + 1) : s.StartsWith("mtp:") ? s.Substring(4) : s; }

        /// <summary>대상 폴더에 이미 있는 이름 (같은 이름 처리용)</summary>
        static HashSet<string> ChildNames(IShellItem folder) => new HashSet<string>(Children(folder).Select(c => Name(c, SIGDN_NORMALDISPLAY) ?? ""), StringComparer.OrdinalIgnoreCase);

        // ═══════════ 복사 · 이동 (셸 엔진) ═══════════
        sealed class Sink : IFileOperationProgressSink
        {
            readonly Job _job;
            public Sink(Job j) { _job = j; }
            const int CANCEL = unchecked((int)0x800704C7);
            int Go()
            {
                // 일시정지: 콜백 안에서 기다리면 셸 엔진도 멈춘다
                if (_job.Paused) try { _job.Wait(); } catch (OperationCanceledException) { }
                return _job.Canceled ? CANCEL : 0;
            }
            public int StartOperations() => Go();
            public int FinishOperations(int hr) => 0;
            public int PreRenameItem(uint f, IShellItem i, string n) => Go();
            public int PostRenameItem(uint f, IShellItem i, string n, int hr, IShellItem c) => 0;
            public int PreMoveItem(uint f, IShellItem i, IShellItem d, string n) { _job.Current = Name(i, SIGDN_NORMALDISPLAY); return Go(); }
            public int PostMoveItem(uint f, IShellItem i, IShellItem d, string n, int hr, IShellItem c) => Post(i, hr);
            public int PreCopyItem(uint f, IShellItem i, IShellItem d, string n) { _job.Current = Name(i, SIGDN_NORMALDISPLAY); return Go(); }
            public int PostCopyItem(uint f, IShellItem i, IShellItem d, string n, int hr, IShellItem c) => Post(i, hr);
            public int PreDeleteItem(uint f, IShellItem i) => Go();
            public int PostDeleteItem(uint f, IShellItem i, int hr, IShellItem c) => 0;
            public int PreNewItem(uint f, IShellItem d, string n) => Go();
            public int PostNewItem(uint f, IShellItem d, string n, string t, uint a, int hr, IShellItem c) => 0;
            public int UpdateProgress(uint total, uint done)
            {
                // 셸이 알려 주는 작업량 (복사는 대개 바이트 단위)
                if (total > 0)
                {
                    long t = total, d = done;
                    if (_job.TotalBytes < t) Interlocked.Exchange(ref _job.TotalBytes, t);
                    long prev = Interlocked.Exchange(ref _job.DoneBytes, d);
                    if (d > prev) { Interlocked.Add(ref _job.CopiedBytes, d - prev); Interlocked.Exchange(ref _job.Work, d); }
                }
                return Go();
            }
            public int ResetTimer() => 0; public int PauseTimer() => 0; public int ResumeTimer() => 0;
            int Post(IShellItem i, int hr)
            {
                bool folder = (Attrs(i, SFGAO_FOLDER | SFGAO_STREAM) & (SFGAO_FOLDER | SFGAO_STREAM)) == SFGAO_FOLDER;
                if (hr < 0 && hr != CANCEL && hr != unchecked((int)0x80270000) /*COPYENGINE_S_*/)
                    lock (_job.Failed) _job.Failed.Add(new FileItem { Src = Name(i, SIGDN_NORMALDISPLAY), Error = new System.ComponentModel.Win32Exception(hr).Message + " (0x" + hr.ToString("X8") + ")" });
                else if (!folder) Interlocked.Increment(ref _job.DoneFiles);
                return Go();
            }
        }

        /// <summary>원본이나 대상이 기기(MTP)인 작업: STA 스레드에서 IFileOperation</summary>
        public static void Run(Job job)
        {
            Exception err = null;
            var th = new Thread(() => { try { RunSta(job); } catch (Exception ex) { err = ex; } }) { IsBackground = true, Name = "shellcopy" };
            th.SetApartmentState(ApartmentState.STA);
            th.Start(); th.Join();
            if (err != null) throw err;
        }

        static void RunSta(Job job)
        {
            var s = job.Spec;
            job.Plan = I18n.T("휴대폰 · 기기 (Windows 셸 복사, MTP)") + (s.Verify ? " · " + I18n.T("검증은 기기에서 지원하지 않음") : "");
            var dest = Is(s.Dest) ? Resolve(s.Dest, true) : ResolveFs(s.Dest, true);
            var have = ChildNames(dest);
            var items = new List<IShellItem>();
            foreach (var src in s.Sources)
            {
                var it = Is(src) ? Resolve(src) : ResolveFs(src, false);
                string nm = Name(it, SIGDN_NORMALDISPLAY);
                // 같은 표시 이름 규칙(알려진 확장자 숨김 설정 포함)으로 비교
                Interlocked.Increment(ref job.TotalFiles);
                if (have.Contains(nm))
                {
                    var mode = s.Conflict;
                    if (mode == Conflict.Ask && job.Ask != null)
                    {
                        var (ch, all) = job.Ask(job, new ConflictInfo { Item = new FileItem { Src = src, Size = File.Exists(src) ? new FileInfo(src).Length : 0 }, Dst = s.Dest + "\\" + nm, SrcTime = File.Exists(src) ? File.GetLastWriteTime(src) : DateTime.Now, DstTime = DateTime.MinValue });
                        if (ch == ConflictChoice.Cancel) { job.Cancel(); return; }
                        mode = ch == ConflictChoice.Overwrite ? Conflict.Overwrite : ch == ConflictChoice.Rename ? Conflict.Rename : ch == ConflictChoice.Newer ? Conflict.Newer : Conflict.Skip;
                        if (all) s.Conflict = mode;
                    }
                    if (mode == Conflict.Skip || mode == Conflict.Changed || mode == Conflict.Ask) { Interlocked.Increment(ref job.SkippedFiles); Interlocked.Increment(ref job.DoneFiles); continue; }
                    if (mode == Conflict.Rename) { job.Notes.Add(I18n.F("이름을 바꿔 복사: {0}", nm)); }
                }
                items.Add(it);
            }
            job.ScanDone = true;
            if (items.Count == 0) return;
            var op = (IFileOperation)new FileOperationRCW();
            // 창 없이 · 묻지 않고 · 같은 이름은 위에서 정한 대로
            uint flags = 0x0004 /*SILENT*/ | 0x0400 /*NOERRORUI*/ | 0x0200 /*NOCONFIRMMKDIR*/ | 0x0010 /*NOCONFIRMATION*/;
            if (s.Conflict == Conflict.Rename) flags |= 0x0008 /*RENAMEONCOLLISION*/;
            if (s.Conflict == Conflict.Newer) flags |= 0x00400000 /*FOFX_KEEPNEWERFILE*/;
            op.SetOperationFlags(flags);
            var sink = new Sink(job);
            op.Advise(sink, out uint cookie);
            foreach (var it in items) { int hr = s.Op == OpKind.Move ? op.MoveItem(it, dest, null, IntPtr.Zero) : op.CopyItem(it, dest, null, IntPtr.Zero); if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
            long before = Interlocked.Read(ref job.DoneFiles);
            int r = op.PerformOperations();
            op.Unadvise(cookie);
            // 폴더째 옮기면 파일마다 알려 주지 않음 → 항목 수로
            if (r >= 0 && Interlocked.Read(ref job.DoneFiles) == before) Interlocked.Add(ref job.DoneFiles, items.Count);
            if (job.Canceled) throw new OperationCanceledException();
            if (r < 0 && job.Failed.Count == 0) throw new IOException(I18n.T("기기 복사 실패") + ": " + new System.ComponentModel.Win32Exception(r).Message + " (0x" + r.ToString("X8") + ")");
            Marshal.ReleaseComObject(op);
        }

        static IShellItem NewFolder(IShellItem parent, string name)
        {
            var op = (IFileOperation)new FileOperationRCW();
            op.SetOperationFlags(0x0004 | 0x0400 | 0x0200 | 0x0010);
            int hr = op.NewItem(parent, 0x10 /*FILE_ATTRIBUTE_DIRECTORY*/, name, null, IntPtr.Zero);
            if (hr >= 0) hr = op.PerformOperations();
            Marshal.ReleaseComObject(op);
            if (hr < 0) throw new IOException(I18n.F("기기에 폴더를 만들지 못함: {0}", name) + " (0x" + hr.ToString("X8") + ")");
            return Children(parent).FirstOrDefault(c => string.Equals(Name(c, SIGDN_NORMALDISPLAY), name, StringComparison.OrdinalIgnoreCase));
        }

        static IShellItem ResolveFs(string p, bool folder)
        {
            p = Path.GetFullPath(p);
            if (folder && !Directory.Exists(p)) Directory.CreateDirectory(p);
            if (SHCreateItemFromParsingName(p, IntPtr.Zero, ref IID_ShellItem, out var si) != 0) throw new IOException(I18n.F("찾을 수 없음: {0}", p));
            return si;
        }

        // ═══════════ USB · SD 카드 ═══════════
        /// <summary>이동식 드라이브 (USB 메모리 · SD 카드 · 외장 디스크 중 이동식으로 보이는 것)</summary>
        public static List<DriveInfo> Removable()
        {
            var r = new List<DriveInfo>();
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    if (!d.IsReady) continue;
                    if (d.DriveType == DriveType.Removable) { r.Add(d); continue; }
                    // USB 로 붙은 외장 SSD · HDD (DriveType 은 Fixed 로 나옴)
                    if (d.DriveType == DriveType.Fixed && d.Name.Length <= 3 && !string.Equals(d.Name, Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase) && Native.Volume(d.Name).Kind == Native.Kind.Removable) r.Add(d);
                }
            }
            catch { }
            return r;
        }
        public static string DriveLabel(DriveInfo d)
        {
            string lab = ""; try { lab = d.VolumeLabel; } catch { }
            return d.Name.TrimEnd('\\') + " " + (string.IsNullOrWhiteSpace(lab) ? I18n.T("이동식 디스크") : lab) + " · " + I18n.F("{0} 남음", Kit.Size(d.AvailableFreeSpace)) + " (" + d.DriveFormat + ")";
        }

        /// <summary>대상이 있는 USB · SD 카드를 안전하게 꺼내기 (탐색기의 '꺼내기' 와 같음). 성공하면 true</summary>
        public static bool Eject(string path)
        {
            string root = Path.GetPathRoot(Path.GetFullPath(path));
            if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\") || App.Test.Length > 0) return false;
            bool ok = false;
            var th = new Thread(() =>
            {
                try
                {
                    var t = Type.GetTypeFromProgID("Shell.Application");
                    dynamic sh = Activator.CreateInstance(t);
                    dynamic it = sh.NameSpace(17).ParseName(root);   // 17 = 내 PC
                    if (it == null) return;
                    it.InvokeVerb("Eject");
                    for (int i = 0; i < 20 && !ok; i++) { Thread.Sleep(250); try { ok = !new DriveInfo(root).IsReady; } catch { ok = true; } }
                }
                catch (Exception ex) { Kit.Log("꺼내기 실패: " + ex.Message); }
            }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join(10000);
            return ok;
        }

        // ═══════════ 클립보드: 휴대폰에서 복사한 항목 (Shell IDList Array) ═══════════
        [DllImport("shell32.dll")] static extern int SHCreateItemFromIDList(IntPtr pidl, ref Guid riid, out IShellItem item);
        [DllImport("shell32.dll")] static extern IntPtr ILCombine(IntPtr a, IntPtr b);
        [DllImport("shell32.dll")] static extern void ILFree(IntPtr p);
        /// <summary>CF_HDROP 이 없을 때 (휴대폰 안 항목을 복사함): 'Shell IDList Array' 에서 위치들</summary>
        public static List<string> FromIdList(byte[] cida)
        {
            var res = new List<string>();
            if (cida == null || cida.Length < 8) return res;
            int n = BitConverter.ToInt32(cida, 0);
            var h = GCHandle.Alloc(cida, GCHandleType.Pinned);
            try
            {
                IntPtr b = h.AddrOfPinnedObject();
                IntPtr parent = b + BitConverter.ToInt32(cida, 4);
                for (int i = 1; i <= n; i++)
                {
                    IntPtr full = ILCombine(parent, b + BitConverter.ToInt32(cida, 4 + 4 * i));
                    try { if (SHCreateItemFromIDList(full, ref IID_ShellItem, out var it) == 0) res.Add(Describe(it)); }
                    finally { ILFree(full); }
                }
            }
            catch (Exception ex) { Kit.Log("IDList 읽기 실패: " + ex.Message); }
            finally { h.Free(); }
            return res;
        }

        // ═══════════ 고르기 (새 Windows 대화 상자, 기기 폴더도) ═══════════
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogRCW { }
        [ComImport, Guid("d57c7288-d4ad-4768-be02-9d969532d960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint c, IntPtr f); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i);
            void Advise(IntPtr e, out uint c); void Unadvise(uint c);
            void SetOptions(uint o); void GetOptions(out uint o);
            void SetDefaultFolder(IShellItem i); void SetFolder(IShellItem i); void GetFolder(out IShellItem i); void GetCurrentSelection(out IShellItem i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string n); void GetFileName(out IntPtr n);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t); void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string t); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
            void GetResult(out IShellItem i);
            void AddPlace(IShellItem i, int fdap); void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string e); void Close(int hr); void SetClientGuid(ref Guid g); void ClearClientData(); void SetFilter(IntPtr f);
            void GetResults(out IShellItemArray a); void GetSelectedItems(out IShellItemArray a);
        }

        /// <summary>폴더 고르기 — 휴대폰 같은 기기 폴더도 고를 수 있음. 표기(경로 또는 mtp:…) 또는 null</summary>
        public static string PickFolder(System.Windows.Forms.IWin32Window owner, string title, bool startAtPc)
        {
            var d = (IFileOpenDialog)new FileOpenDialogRCW();
            d.SetOptions(0x20 /*PICKFOLDERS*/ | 0x800 /*PATHMUSTEXIST*/ | 0x2000 /*ALLNONSTORAGEITEMS*/ | 0x02000000 /*DONTADDTORECENT*/);
            d.SetTitle(I18n.T(title)); d.SetOkButtonLabel(I18n.T("이 폴더로"));
            if (startAtPc) d.SetFolder(ThisPc());
            if (d.Show(owner?.Handle ?? IntPtr.Zero) != 0) return null;
            d.GetResult(out var r);
            return Describe(r);
        }

        /// <summary>파일 고르기 — 휴대폰 안의 사진 · 동영상도 (여러 개)</summary>
        public static List<string> PickFiles(System.Windows.Forms.IWin32Window owner, string title)
        {
            var d = (IFileOpenDialog)new FileOpenDialogRCW();
            d.SetOptions(0x200 /*ALLOWMULTISELECT*/ | 0x800 | 0x1000 /*FILEMUSTEXIST*/ | 0x2000 /*ALLNONSTORAGEITEMS*/ | 0x02000000);
            d.SetTitle(I18n.T(title));
            d.SetFolder(ThisPc());
            if (d.Show(owner?.Handle ?? IntPtr.Zero) != 0) return null;
            d.GetResults(out var arr);
            arr.GetCount(out uint n);
            var res = new List<string>();
            for (uint i = 0; i < n; i++) if (arr.GetItemAt(i, out var it) == 0) res.Add(Describe(it));
            return res;
        }
    }
}

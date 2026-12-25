// 탐색기의 메뉴와 같은 것들: 새로 만들기(설치된 프로그램의 서식) · 연결 프로그램 목록 · 보내기 · ISO / VHD 붙이기 · 꺼내기 · 포맷 · 속성 값(그림 크기 · 길이 · 가수 …)
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    /// <summary>'새로 만들기' 에 나오는 문서 종류 (레지스트리의 ShellNew)</summary>
    public static class NewItems
    {
        public sealed class Kind { public string Ext, Name, Template; public byte[] Data; }
        static List<Kind> _all; public static List<Kind> All()
        {
            if (_all != null) return _all; var r = new List<Kind>(); try
            {
                foreach (var ext in Registry.ClassesRoot.GetSubKeyNames().Where(n => n.StartsWith(".") && n.Length < 16)) using (var k = Registry.ClassesRoot.OpenSubKey(ext))
                    {
                        if (k == null || ext == ".lnk" || ext == ".library-ms" || ext == ".contact") continue; var prog = k.GetValue("") as string; foreach (var sub in new[] { "ShellNew", prog != null ? prog + "\\ShellNew" : null }.Concat(k.GetSubKeyNames().Where(x => x != "ShellNew").Select(x => x + "\\ShellNew")).Where(x => x != null).Distinct()) using (var s = k.OpenSubKey(sub)) { if (s == null) continue; var names = s.GetValueNames(); var x = new Kind { Ext = ext }; if (names.Contains("FileName", StringComparer.OrdinalIgnoreCase)) { x.Template = Find(s.GetValue("FileName") as string); if (x.Template == null) continue; } else if (s.GetValue("Data") is byte[] d) x.Data = d; else if (s.GetValue("Data") is string t) x.Data = Encoding.Default.GetBytes(t); else if (!names.Contains("NullFile", StringComparer.OrdinalIgnoreCase)) continue; x.Name = Icons.TypeName(new VItem { Name = "x" + ext }); if (x.Name.Length == 0) x.Name = ext.Substring(1).ToUpperInvariant(); r.Add(x); break; }
                    }
            }
            catch (Exception ex) { Kit.Log("새로 만들기 목록: " + ex.Message); }
            if (!r.Any(x => x.Ext == ".txt")) r.Add(new Kind { Ext = ".txt", Name = I18n.T("텍스트 문서") }); return _all = r.GroupBy(x => x.Ext).Select(g => g.First()).OrderBy(x => x.Name, StringComparer.CurrentCulture).ToList();
        }
        static string Find(string f) { if (string.IsNullOrEmpty(f)) return null; f = Environment.ExpandEnvironmentVariables(f); foreach (var p in new[] { f, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Templates), f), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonTemplates), f), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "ShellNew", f) }) try { if (Path.IsPathRooted(p) && File.Exists(p)) return p; } catch (ArgumentException) { } return null; }
        /// <summary>폴더에 새 문서를 만들고 이름을 돌려줌 (겹치면 (2) …)</summary>
        public static string Make(string dir, Kind k) { var p = Engine.Unique(Path.Combine(dir, I18n.F("새 {0}", new string(k.Name.Where(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) < 0).ToArray())) + k.Ext)); if (k.Template != null) { File.Copy(k.Template, p); File.SetAttributes(p, FileAttributes.Normal); File.SetLastWriteTime(p, DateTime.Now); } else File.WriteAllBytes(p, k.Data ?? new byte[0]); UndoLog.Made(p); OpLog.Add(I18n.F("새 파일: {0}", p)); return Path.GetFileName(p); }
        public static void Menu(Fm f, ToolStripItemCollection m)
        {
            void Add(string tx, string key, Action a) => m.Add(new ToolStripMenuItem(I18n.T(tx), null, (s, e) => f.Safe(a)) { ShortcutKeyDisplayString = key }); Add("폴더", Cmds.KeyText("file.mkdir"), () => f.Run("file.mkdir")); Add("바로 가기 · 링크…", Cmds.KeyText("file.link"), () => f.Run("file.link")); Add("빈 파일…", Cmds.KeyText("file.new"), () => f.Run("file.new")); m.Add(new ToolStripSeparator());
            foreach (var k in All()) { var x = k; m.Add(new ToolStripMenuItem(k.Name.Replace("&", "&&"), Icons.Get(new VItem { Name = "x" + k.Ext, Path = "x" + k.Ext }, false), (s, e) => f.Safe(() => { var n = Make(f.Act.Loc, x); f.Act.Go(f.Act.Loc, n, false); f.RenameSoon(n); }))); }
        }
    }

    /// <summary>연결 프로그램 · 보내기</summary>
    public static class OpenWith
    {
        [ComImport, Guid("973810ae-9599-4b88-9e4d-6ee98c9552da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IEnumAssocHandlers { [PreserveSig] int Next(uint n, [MarshalAs(UnmanagedType.Interface)] out IAssocHandler h, out uint got); }
        [ComImport, Guid("F04061AC-1659-4a3f-A954-775AA57FC083"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAssocHandler { [PreserveSig] int GetName([MarshalAs(UnmanagedType.LPWStr)] out string n); [PreserveSig] int GetUIName([MarshalAs(UnmanagedType.LPWStr)] out string n); [PreserveSig] int GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] out string p, out int i); [PreserveSig] int IsRecommended(); [PreserveSig] int MakeDefault([MarshalAs(UnmanagedType.LPWStr)] string d); [PreserveSig] int Invoke([MarshalAs(UnmanagedType.Interface)] object data); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHAssocEnumHandlers(string ext, int filter, [MarshalAs(UnmanagedType.Interface)] out IEnumAssocHandlers e); [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string p, IntPtr bc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem o); [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IShellItem { [PreserveSig] int BindToHandler(IntPtr bc, ref Guid h, ref Guid i, [MarshalAs(UnmanagedType.Interface)] out object o); }
        public static List<string> Names(string ext) { var r = new List<string>(); Each(ext, (h, n) => { r.Add(n); return false; }); return r; }
        static void Each(string ext, Func<IAssocHandler, string, bool> f) { if (SHAssocEnumHandlers(ext, 1, out var e) != 0) return; var seen = new HashSet<string>(); while (e.Next(1, out var h, out uint got) == 0 && got == 1) { if (h.GetUIName(out var n) != 0 || string.IsNullOrEmpty(n) || !seen.Add(n)) continue; if (f(h, n)) return; if (seen.Count > 30) return; } }
        public static void Run(string file, string name) { bool ok = false; Each(Path.GetExtension(file), (h, n) => { if (n != name) return false; var g = typeof(IShellItem).GUID; Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(file, IntPtr.Zero, ref g, out var it)); var bh = new Guid("B8C0BD9F-ED24-455c-83E6-D5390C4FE8C4"); var id = new Guid("0000010e-0000-0000-C000-000000000046"); Marshal.ThrowExceptionForHR(it.BindToHandler(IntPtr.Zero, ref bh, ref id, out var data)); Marshal.ThrowExceptionForHR(h.Invoke(data)); return ok = true; }); if (!ok) throw new IOException(I18n.F("찾을 수 없음: {0}", name)); }
        public static ToolStripMenuItem Menu(Fm f, VItem v)
        {
            var m = new ToolStripMenuItem(I18n.T("연결 프로그램")); m.DropDown.Renderer = new TMenuRenderer(); m.DropDownItems.Add("…"); bool done = false; m.DropDownOpening += (s, e) => { if (done) return; done = true; m.DropDownItems.Clear(); try { foreach (var n in Names("." + v.Ext)) { var x = n; m.DropDownItems.Add(n.Replace("&", "&&"), null, (a, b) => f.Safe(() => Run(v.Path, x))); } } catch (Exception ex) { Kit.Log("연결 프로그램: " + ex.Message); } if (m.DropDownItems.Count > 0) m.DropDownItems.Add(new ToolStripSeparator()); m.DropDownItems.Add(I18n.T("다른 프로그램 고르기 · 기본으로 정하기…"), null, (a, b) => f.Run("file.openwith")); }; return m;
        }
        /// <summary>보내기 폴더의 것 (프로그램 · 폴더 바로 가기). 압축 폴더 · 메일처럼 특별한 것은 'Windows 메뉴…' 로</summary>
        public static ToolStripMenuItem SendTo(Fm f, List<VItem> t)
        {
            var m = new ToolStripMenuItem(I18n.T("보내기")); m.DropDown.Renderer = new TMenuRenderer(); m.DropDownItems.Add("…"); bool done = false; m.DropDownOpening += (s, e) =>
            {
                if (done) return; done = true; m.DropDownItems.Clear(); var ps = t.Select(v => v.Path).ToList(); m.DropDownItems.Add(I18n.T("바탕 화면에 바로 가기 만들기"), null, (a, b) => f.Safe(() => { var made = new List<string>(); foreach (var v in t) { var l = Engine.Unique(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), v.Base + ".lnk")); ShellLink.Create(l, v.Path); made.Add(l); } UndoLog.Made(made.ToArray()); }));
                foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Removable && d.IsReady)) { var r = d.Name; m.DropDownItems.Add(Device.DriveLabel(d), null, (a, b) => f.Safe(() => Ops.Transfer(t, f.Act.Loc, r, false))); }
                try { foreach (var l in Directory.GetFiles(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "*.lnk").OrderBy(x => x)) { var tg = ShellLink.Target(l); if (string.IsNullOrEmpty(tg) || string.Equals(tg, Kit.ExePath, StringComparison.OrdinalIgnoreCase)) continue; bool dir = Directory.Exists(tg); if (!dir && !File.Exists(tg)) continue; var x = l; m.DropDownItems.Add(Path.GetFileNameWithoutExtension(l).Replace("&", "&&"), null, (a, b) => f.Safe(() => { if (dir) Ops.Transfer(t, f.Act.Loc, tg, false); else Fm.Start(x, string.Join(" ", ps.Select(Kit.Quote)), f.Act.Loc); })); } } catch (Exception ex) { Kit.Log("보내기: " + ex.Message); }
            }; return m;
        }
    }

    /// <summary>드라이브 일: 붙이기 · 꺼내기 · 포맷 · 이름</summary>
    public static class DriveX
    {
        [DllImport("shell32.dll")] static extern uint SHFormatDrive(IntPtr h, uint drive, uint fmt, uint opt); [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetVolumeLabelW(string root, string name);
        public static readonly string[] Images = { "iso", "img", "vhd", "vhdx" };
        /// <summary>Windows 의 '탑재' 로 붙임 (VHD 는 Windows 가 관리자 확인을 물을 수 있음)</summary>
        public static void Mount(string file) { if (App.Test.Length > 0) throw new IOException("test"); ShellX.Verb(file, "mount"); }
        public static bool IsDisc(string root) { try { return new DriveInfo(root.Substring(0, 1)).DriveType == DriveType.CDRom; } catch { return false; } }
        public static void Eject(string root) { if (App.Test.Length > 0) throw new IOException("test"); ShellX.Verb(root, "eject"); }
        static string Rt(string p) { try { return Path.GetPathRoot(Path.GetFullPath(p)).TrimEnd('\\').ToUpperInvariant(); } catch { return ""; } }
        /// <summary>지금 이 드라이브를 쓰는 작업이 있으면 그 이름</summary>
        public static string Working(string root) { string d = Rt(root); foreach (var j in Jobs.Active) foreach (var p in j.Spec.Sources.Concat(new[] { j.Spec.Dest })) if (p != null && (Rt(Vfs.KindOf(p) == Place.Archive ? Vfs.ArcFile(p) : p) == d || Vfs.KindOf(p) == Place.Local && Rt(Native.Real(p)) == d)) return j.Name; return UndoLog.Busy ? I18n.T("되돌리기") : null; }
        /// <summary>포맷하면 안 되는 까닭 (괜찮으면 null): Windows · 이 앱 · 앱의 자료 · 내 사용자 폴더 · 가상 메모리가 있는 드라이브, 작업 중인 드라이브</summary>
        public static string NoFormat(string root)
        {
            string d = Rt(root); if (d.Length != 2) return I18n.T("드라이브가 아닙니다."); if (d == Rt(Environment.SystemDirectory)) return I18n.T("Windows 가 있는 드라이브입니다.");
            foreach (var p in new[] { Kit.ExePath, Kit.DataDir, Find.Hub.Folder() }) if (Rt(p) == d || Rt(Native.Real(p)) == d) return I18n.T("SwiftHaul 이나 그 자료가 있는 드라이브입니다.");
            foreach (var p in new[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) }) if (p.Length > 0 && Rt(p) == d) return I18n.T("내 문서 · 사진 같은 폴더가 있는 드라이브입니다.");
            if (Native.Exists(d + "\\pagefile.sys") || Native.Exists(d + "\\swapfile.sys")) return I18n.T("Windows 가 가상 메모리로 쓰는 드라이브입니다."); var w = Working(d); return w != null ? I18n.F("작업이 이 드라이브를 쓰고 있습니다: {0}", w) : null;
        }
        /// <summary>글자를 직접 쳐야 넘어감 (글자 + 이름을 보여 줌). 그다음 Windows 의 포맷 창이 한 번 더 물음</summary>
        public static void AskFormat(IWin32Window o, IntPtr h, string root)
        {
            var no = NoFormat(root); if (no != null) { Dialogs.Info(o, I18n.T("이 드라이브는 포맷할 수 없습니다.") + "\n\n" + no); return; } string d = Rt(root), what = d; try { var i = new DriveInfo(d); what = d + "  " + i.VolumeLabel + " · " + Kit.Size(i.TotalSize) + (i.IsReady ? " · " + I18n.F("쓰는 중 {0}", Kit.Size(i.TotalSize - i.TotalFreeSpace)) : ""); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            var t = Dialogs.Input(o, I18n.F("{0}\n\n포맷하면 이 드라이브의 모든 파일이 사라지고 되돌릴 수 없습니다.\n계속하려면 드라이브 글자 {1} 를 그대로 치세요.", what, d), "", "포맷"); if (t == null) return; if (!string.Equals(t.Trim(), d, StringComparison.OrdinalIgnoreCase)) { Dialogs.Info(o, I18n.T("드라이브 글자가 달라 그만두었습니다.")); return; }
            no = NoFormat(root); if (no != null) throw new IOException(no); Format(h, root);
        }
        static void Format(IntPtr h, string root) { if (App.Test.Length > 0) throw new IOException("test"); uint r = SHFormatDrive(h, (uint)(char.ToUpperInvariant(root[0]) - 'A'), 0xFFFF, 0); if (r == 0xFFFFFFFF) throw new IOException(I18n.T("포맷 창을 열지 못했습니다.")); }
        /// <summary>드라이브 이름 바꾸기. PC 안의 드라이브는 관리자 권한이 필요해 Windows 속성 창으로 안내</summary>
        public static bool Label(string root, string name) { if (SetVolumeLabelW(root, name)) return true; int e = Marshal.GetLastWin32Error(); if (e == 5) return false; throw Native.Err(null, root, e); }
    }

    /// <summary>Windows 의 속성 값: 그림 크기 · 찍은 날짜 · 길이 · 가수 … 를 뒤에서 읽어 둠</summary>
    public static class Props
    {
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPropertyStore { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out PKEY k); [PreserveSig] int GetValue(ref PKEY k, [In, Out] PropVar v); [PreserveSig] int SetValue(ref PKEY k, [In] PropVar v); [PreserveSig] int Commit(); }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] public struct PKEY { public Guid F; public int Id; } [StructLayout(LayoutKind.Explicit, Size = 24)] sealed class PropVar { [FieldOffset(0)] public ushort Vt; [FieldOffset(8)] public IntPtr P; [FieldOffset(8)] public long L; [FieldOffset(8)] public double D; [FieldOffset(8)] public uint U; [FieldOffset(8)] public ushort S; [FieldOffset(16)] public IntPtr P2; ~PropVar() { Clear(); } public void Clear() { PropVariantClear(this); GC.SuppressFinalize(this); } }
        [DllImport("ole32.dll")] static extern int PropVariantClear([In, Out] PropVar v); [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetPropertyStoreFromParsingName(string p, IntPtr bc, int fl, ref Guid iid, out IPropertyStore s); [DllImport("propsys.dll", CharSet = CharSet.Unicode)] static extern int PSGetPropertyKeyFromName(string n, out PKEY k);
        public sealed class Def { public string Id, Title, Name; public int W; public char Kind; public string[] For; }   // Kind: n 수 · t 글 · d 날짜 · l 길이(100ns) · r 별점
        static readonly string[] Img = Pic.In, Aud = Fm.AudioExt.ToArray(), Vid = Fm.VideoExt.ToArray(), Av = Aud.Concat(Vid).ToArray(), Doc = "doc docx xls xlsx ppt pptx pdf hwp hwpx odt rtf msg".Split(' ');
        public static readonly Def[] All =
        {
            new Def { Id = "dim", Title = "그림 크기", Name = "System.Image.Dimensions", W = 100, Kind = 't', For = Img }, new Def { Id = "width", Title = "너비", Name = "System.Image.HorizontalSize", W = 70, Kind = 'n', For = Img }, new Def { Id = "height", Title = "높이", Name = "System.Image.VerticalSize", W = 70, Kind = 'n', For = Img }, new Def { Id = "taken", Title = "찍은 날짜", Name = "System.Photo.DateTaken", W = 128, Kind = 'd', For = Img }, new Def { Id = "camera", Title = "카메라", Name = "System.Photo.CameraModel", W = 120, Kind = 't', For = Img },
            new Def { Id = "dur", Title = "길이", Name = "System.Media.Duration", W = 70, Kind = 'l', For = Av }, new Def { Id = "frame", Title = "영상 크기", Name = "System.Video.FrameWidth", W = 90, Kind = 'n', For = Vid }, new Def { Id = "frameh", Title = "영상 높이", Name = "System.Video.FrameHeight", W = 80, Kind = 'n', For = Vid }, new Def { Id = "bitrate", Title = "비트레이트", Name = "System.Audio.EncodingBitrate", W = 90, Kind = 'n', For = Av },
            new Def { Id = "mtitle", Title = "제목", Name = "System.Title", W = 160, Kind = 't', For = Av.Concat(Doc).Concat(Img).ToArray() }, new Def { Id = "artist", Title = "가수", Name = "System.Music.Artist", W = 130, Kind = 't', For = Av }, new Def { Id = "album", Title = "앨범", Name = "System.Music.AlbumTitle", W = 130, Kind = 't', For = Av }, new Def { Id = "track", Title = "트랙", Name = "System.Music.TrackNumber", W = 50, Kind = 'n', For = Av }, new Def { Id = "genre", Title = "장르", Name = "System.Music.Genre", W = 90, Kind = 't', For = Av }, new Def { Id = "year", Title = "연도", Name = "System.Media.Year", W = 60, Kind = 'n', For = Av },
            new Def { Id = "author", Title = "만든 이", Name = "System.Author", W = 110, Kind = 't', For = Doc.Concat(Img).ToArray() }, new Def { Id = "pages", Title = "쪽", Name = "System.Document.PageCount", W = 50, Kind = 'n', For = Doc }, new Def { Id = "tags", Title = "태그", Name = "System.Keywords", W = 130, Kind = 't', For = Img.Concat(Av).Concat(Doc).ToArray() }, new Def { Id = "rating", Title = "별점", Name = "System.Rating", W = 70, Kind = 'r', For = Img.Concat(Av).Concat(Doc).ToArray() }, new Def { Id = "comment", Title = "설명", Name = "System.Comment", W = 160, Kind = 't', For = Img.Concat(Av).Concat(Doc).ToArray() },
        };
        static readonly ConcurrentDictionary<string, PKEY> _keys = new ConcurrentDictionary<string, PKEY>(); static PKEY Key(string n) => _keys.GetOrAdd(n, x => PSGetPropertyKeyFromName(x, out var k) == 0 ? k : default(PKEY));
        /// <summary>파일 하나에서 읽기 (STA 가 아니어도 됨). 없는 값은 빠짐</summary>
        public static Dictionary<string, object> Read(string path, IEnumerable<Def> want)
        {
            var r = new Dictionary<string, object>(); var g = typeof(IPropertyStore).GUID; if (SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, 0, ref g, out var s) != 0 || s == null) return r;
            try { foreach (var d in want) { var k = Key(d.Name); var v = new PropVar(); if (s.GetValue(ref k, v) == 0 && v.Vt != 0) { var o = Val(v); if (o != null) { if (d.Kind == 'd' && o is long ft) o = DateTime.FromFileTimeUtc(ft).ToLocalTime(); if (d.Kind == 'n' && !(o is long)) o = o is double q ? (long)q : (object)null; if (d.Kind == 't') o = o.ToString().Trim('\u200e', '\u200f', ' '); if (o != null && !(o is string z && z.Length == 0)) r[d.Id] = o; } } v.Clear(); } } finally { Marshal.ReleaseComObject(s); } return r;
        }
        static object Val(PropVar v)
        {
            switch (v.Vt) { case 31: return Marshal.PtrToStringUni(v.P); case 30: return Marshal.PtrToStringAnsi(v.P); case 8: return Marshal.PtrToStringBSTR(v.P); case 2: return (long)(short)v.S; case 18: return (long)v.S; case 3: case 22: return (long)(int)v.U; case 19: case 23: return (long)v.U; case 20: case 21: return v.L; case 5: return v.D; case 64: return v.L; case 0x101F: { int n = (int)(v.L & 0xFFFFFFFF); if (n > 200) n = 200; var l = new List<string>(); for (int i = 0; i < n; i++) l.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(v.P2, i * IntPtr.Size))); return string.Join("; ", l); } } return null;
        }
        public static string Text(Def d, object o) { if (o == null) return ""; switch (d.Kind) { case 'l': { var t = TimeSpan.FromTicks((long)o); return t.TotalHours >= 1 ? (int)t.TotalHours + t.ToString(@"\:mm\:ss") : t.ToString(@"m\:ss"); } case 'd': return GCol.D((DateTime)o); case 'r': return o is long n && n > 0 ? new string('★', n >= 99 ? 5 : n >= 75 ? 4 : n >= 50 ? 3 : n >= 25 ? 2 : 1) : ""; case 'n': return d.Id == "bitrate" ? (long)o / 1000 + " kbps" : o.ToString(); default: return o.ToString(); } }

        // ── 목록의 열: 보일 때 뒤에서 읽음 ──
        static readonly Dictionary<string, Dictionary<string, object>> _c = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase); static readonly LinkedList<VItem> _q = new LinkedList<VItem>(); static readonly HashSet<string> _p = new HashSet<string>(StringComparer.OrdinalIgnoreCase); static Thread _t; static string CK(VItem v) => v.Path + "|" + v.Time.Ticks + "|" + v.Size;
        public static bool Can(VItem v) => !v.Dir && !v.Up && (v.Attr & (0x400000 | 0x40000 | Native.A_OFFLINE)) == 0 && Vfs.KindOf(v.Path) == Place.Local && _exts.Contains(v.Ext); static readonly HashSet<string> _exts = new HashSet<string>(All.SelectMany(d => d.For), StringComparer.OrdinalIgnoreCase);
        /// <summary>벌써 읽었으면 값, 아니면 뒤에서 읽게 하고 null</summary>
        public static object Get(VItem v, Def d, bool now = false)
        {
            if (!Can(v) || Array.IndexOf(d.For, v.Ext) < 0) return null; var k = CK(v); lock (_q) { if (_c.TryGetValue(k, out var m)) return m.TryGetValue(d.Id, out var o) ? o : null; if (!now) { if (_p.Add(k)) { _q.AddFirst(v); while (_q.Count > 3000) { _p.Remove(CK(_q.Last.Value)); _q.RemoveLast(); } if (_t == null) { _t = new Thread(Loop) { IsBackground = true, Name = "props", Priority = ThreadPriority.BelowNormal }; _t.SetApartmentState(ApartmentState.STA); _t.Start(); } Monitor.Pulse(_q); } return null; } }
            var r = One(v); lock (_q) { Store(k, r); } return r.TryGetValue(d.Id, out var z) ? z : null;
        }
        static Dictionary<string, object> One(VItem v) { try { return Read(v.Path, All.Where(d => Array.IndexOf(d.For, v.Ext) >= 0)); } catch (Exception) { return new Dictionary<string, object>(); } } static void Store(string k, Dictionary<string, object> r) { if (_c.Count > 20000) _c.Clear(); _c[k] = r; }
        static void Loop() { while (true) { VItem v; lock (_q) { while (_q.Count == 0) Monitor.Wait(_q); v = _q.First.Value; _q.RemoveFirst(); } var r = One(v); bool last; lock (_q) { Store(CK(v), r); _p.Remove(CK(v)); last = _q.Count == 0; } if (last || (Environment.TickCount & 7) == 0) Icons.Poke(); } }
    }
}

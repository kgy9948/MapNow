# MapNowShell.dll 시험 (등록하지 않음): DLL 을 이 프로세스에 직접 불러 탐색기가 하는 순서대로 부름
#   Initialize(놓을 폴더, 끌고 온 파일) → QueryContextMenu(CMF_DEFAULTONLY 또는 보통) → InvokeCommand
# 설정은 MAPNOW_SHELLTEST_* 환경 변수로 (레지스트리를 건드리지 않음).
param([string]$Dll, [string]$Target, [string[]]$Files, [switch]$DefaultOnly, [int]$DragDefault = 1, [string]$Exe = "$env:SystemRoot\System32\hostname.exe", [switch]$Invoke)
$env:MAPNOW_SHELLTEST_DragDefault = "$DragDefault"
$env:MAPNOW_SHELLTEST_Exe = $Exe
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices; using System.Runtime.InteropServices.ComTypes;
[ComImport, Guid("000214E8-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IShellExtInitX { void Initialize(IntPtr pidlFolder, IDataObject d, IntPtr hkey); }
[ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IContextMenuX { [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags); void InvokeCommand(ref CMINVOKECOMMANDINFO ici); void GetCommandString(UIntPtr id, uint type, IntPtr res, IntPtr name, uint cch); }
[ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IClassFactoryX { void CreateInstance(IntPtr outer, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object o); void LockServer(bool l); }
[ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IShellItemArrayX { [return: MarshalAs(UnmanagedType.Interface)] object BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid); }
[StructLayout(LayoutKind.Sequential)] public struct CMINVOKECOMMANDINFO { public int cbSize, fMask; public IntPtr hwnd, lpVerb, lpParameters, lpDirectory; public int nShow, dwHotKey; public IntPtr hIcon; }
public static class S {
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryW(string p);
  [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string n);
  delegate int GetClassObject(ref Guid clsid, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object o);
  [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string p, IntPtr bc, out IntPtr pidl, uint sfgao, out uint attrs);
  [DllImport("shell32.dll", PreserveSig = false)] static extern void SHCreateShellItemArrayFromIDLists(uint n, IntPtr[] pidls, out IShellItemArrayX arr);
  [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
  [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr m);
  [DllImport("user32.dll")] static extern uint GetMenuDefaultItem(IntPtr m, uint byPos, uint flags);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMenuStringW(IntPtr m, uint id, System.Text.StringBuilder s, int max, uint flags);
  public static string Run(string dll, string target, string[] files, bool defOnly, bool invoke) {
    var m = LoadLibraryW(dll); if (m == IntPtr.Zero) return "load failed";
    var gco = (GetClassObject)Marshal.GetDelegateForFunctionPointer(GetProcAddress(m, "DllGetClassObject"), typeof(GetClassObject));
    Guid clsid = new Guid("6A1E5C1B-3F4D-4B8E-9C2A-4D61A7B3E0F5"), iCF = typeof(IClassFactoryX).GUID, iInit = typeof(IShellExtInitX).GUID;
    object cf; int hr = gco(ref clsid, ref iCF, out cf); if (hr != 0) return "DllGetClassObject " + hr.ToString("X");
    object o; ((IClassFactoryX)cf).CreateInstance(IntPtr.Zero, ref iInit, out o);
    IntPtr tp; uint a; SHParseDisplayName(target, IntPtr.Zero, out tp, 0, out a);
    var pidls = new IntPtr[files.Length]; for (int i = 0; i < files.Length; i++) SHParseDisplayName(files[i], IntPtr.Zero, out pidls[i], 0, out a);
    IShellItemArrayX arr; SHCreateShellItemArrayFromIDLists((uint)files.Length, pidls, out arr);
    Guid bhData = new Guid("b8c0bd9f-ed24-455c-83e6-d5390c4fe8c4"), iData = typeof(IDataObject).GUID;
    var data = (IDataObject)arr.BindToHandler(IntPtr.Zero, ref bhData, ref iData);
    try { ((IShellExtInitX)o).Initialize(tp, data, IntPtr.Zero); } catch (Exception ex) { return "Initialize failed: " + ex.Message; }
    var menu = CreatePopupMenu();
    int r = ((IContextMenuX)o).QueryContextMenu(menu, 0, 100, 0x7FFF, defOnly ? 1u : 0u);
    var sb = new System.Text.StringBuilder("QueryContextMenu -> " + (r & 0xFFFF) + " ids, items " + GetMenuItemCount(menu));
    uint def = GetMenuDefaultItem(menu, 0, 0);
    if (def != 0xFFFFFFFF) { var t = new System.Text.StringBuilder(256); GetMenuStringW(menu, def, t, 256, 0); sb.Append(", default id " + def + " '" + t + "'"); }
    for (uint i = 0; i < GetMenuItemCount(menu); i++) { var t = new System.Text.StringBuilder(256); GetMenuStringW(menu, i, t, 256, 0x400); sb.Append(" | " + t); }
    if (invoke && def != 0xFFFFFFFF) {
      var ici = new CMINVOKECOMMANDINFO { cbSize = Marshal.SizeOf(typeof(CMINVOKECOMMANDINFO)), lpVerb = (IntPtr)(def - 100), nShow = 1 };
      ((IContextMenuX)o).InvokeCommand(ref ici); sb.Append(" ; invoked");
    }
    return sb.ToString();
  }
}
"@
[S]::Run($Dll, $Target, $Files, $DefaultOnly.IsPresent, $Invoke.IsPresent)
